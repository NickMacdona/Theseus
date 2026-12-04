using Theseus.Model.Board;
using Theseus.Model.Mcp;
using System.IO;
using System.Windows.Threading;
using Theseus.App.Services;
using Theseus.Model.Abstractions;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Launching;
using Theseus.Model.Projects;
using Theseus.Model.Sessions;
using Theseus.Model.Stopping;
using Theseus.Model.Terminal;
using Theseus.Model.Settings;
using Theseus.Model.Questions;

namespace Theseus.App.ViewModels;

public sealed partial class ShellViewModel
{
    private string _updaterStates = string.Empty;
    private CardRunCommands? _runCommands;
    private IWorkstreamControl? _workstreamControl;
    private readonly ITabColourAllocator _colours;
    private readonly List<StopStep> _stopQueue = [];
    private readonly ISessionTodoReader _todos;
    private readonly RunEndings _endings;
    private readonly TranscriptFacts _transcripts = new();
    private bool _isSessionsPanelOpen;
    private DispatcherTimer? _closeRecheck;

    /// <summary>
    /// Stops that were asked for before this Theseus started, and have not been agreed to yet.
    ///
    /// A request survives the board being closed on purpose: the session was asked to stop, wrote its
    /// handoff, and nothing ever typed the exit. But completing it silently on the next launch means
    /// starting the board kills sessions within a second, with no chance to change your mind — which
    /// is what happened to two of Nigel's, 0.8s after startup. So they wait here until
    /// he says.
    /// </summary>
    private readonly HashSet<string> _unconfirmed = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Workstreams a Start held back because they still wait on an input. A fresh session with
    /// nothing to read only goes looking for a document that does not exist yet.
    /// </summary>
    private IReadOnlyList<Workstream> _heldForInputs = [];

    /// <summary>How the waiting workstreams were asked to start.</summary>
    private StartMode? _heldForInputsMode;

    /// <summary>Whether that mode was the owner's pick on a card's ▾ menu.</summary>
    private bool _heldForInputsChosenOnTheCard;

    /// <summary>Starts the held-back waiting cards anyway, without their inputs.</summary>
    public Command StartWithoutInputsCommand { get; }

    /// <summary>Leaves the waiting cards unstarted.</summary>
    public Command SkipWaitingCommand { get; }

    /// <summary>Whether a Start is waiting on an answer about cards whose inputs are not accepted yet.</summary>
    public bool HasHeldForInputs => _heldForInputs.Count > 0;

    /// <summary>What the strip says: which cards are waiting, and on what.</summary>
    public string HeldForInputsSummary => Chains?.WaitingSummary(_heldForInputs) ?? string.Empty;

    /// <summary>Starts one workstream.</summary>
    public Command StartCardCommand { get; }

    /// <summary>Starts the ticked cards that can be started.</summary>
    public ReasonedCommand StartSelectedCommand { get; }

    /// <summary>Goes ahead with the stops that were asked for before the board opened.</summary>
    public Command ConfirmStopsCommand { get; }

    /// <summary>Drops them, leaving the sessions running.</summary>
    public Command AbandonStopsCommand { get; }

    /// <summary>Whether there are unfinished stops waiting to be agreed to.</summary>
    public bool HasUnconfirmedStops => UnconfirmedStops().Count > 0;

    /// <summary>What the strip says: how many, and which workstreams they belong to.</summary>
    public string UnconfirmedStopsSummary => new UnconfirmedStopsText([.. UnconfirmedStops().Select(card => card.Title)]).Text;

    /// <summary>
    /// Asks whether workstreams marked paused or blocked should start: true to clear the marks and
    /// start them, false to leave them and start the rest, null to start nothing. Unset, the marked
    /// ones are left alone.
    /// </summary>
    public Func<string, bool, bool?>? ConfirmFlaggedStart { get; set; }

    /// <summary>
    /// What a project's session does to its descendants, through the Theseus tools (1.1e AC 14 to 16), on the board's own
    /// start and stop. Called on the UI thread.
    /// </summary>
    public IWorkstreamControl WorkstreamControl => _workstreamControl ??= new BoardWorkstreamControl(Board,
        StartForSession,
        StopForSession,
        HandInForSession,
        _stores.CardEvents,
        text => Extend(string.IsNullOrWhiteSpace(Notice) ? text : $"{Notice} {text}"),
        () => _clock.UtcNow,
        Refresh)
    {
        IsProjectClosed = IsProjectClosed,
    };

    /// <summary>
    /// A session's start of a descendant (review of PR 3, findings 5 and 6): it resumes the conversation, falling back to
    /// fresh only when there is none, and counts only once a run is recorded; otherwise it says why, from what the start
    /// said, so the session does not try again blindly.
    /// </summary>
    private string? StartForSession(IReadOnlyList<Workstream> workstreams, string trigger)
    {
        string key = workstreams[0].Key;
        int Runs() => _runs.Read().Count(run => string.Equals(run.WorkstreamKey, key, StringComparison.OrdinalIgnoreCase));
        int before = Runs();
        string said = Notice;
        NoticeSeverity saidSeverity = NoticeSeverity;

        Notice = string.Empty;
        // A session's start answers the session; a dialog here would hold every MCP call behind the owner.
        StartMany(workstreams, startMode: StartMode.Resume, explain: false, trigger: trigger);

        if (Runs() > before)
        {
            return null;
        }

        string why = string.IsNullOrWhiteSpace(Notice) ? "Theseus could not start it just now" : Notice;
        if (string.IsNullOrWhiteSpace(Notice))
        {
            SetNotice(saidSeverity, said);
        }

        return $"{workstreams[0].Title} did not start: {why}";
    }

    /// <summary>
    /// A session's stop of a descendant: the stop request, which its session reads when its
    /// turn ends; an idle session, which takes no turn of its own, is woken through its console to take it at once. It
    /// never cuts a turn short, never touches the owner's own Stop all, and never hands the owner text to paste; without
    /// the stop hook it says the user must stop it.
    /// </summary>
    private string? StopForSession(WorkstreamCardViewModel card)
    {
        if (!HookInstallation.IsInstalled(SettingsFile()))
        {
            return $"Theseus's stop hook is not installed, so {card.Title} cannot be asked to stop from here; the user must stop it.";
        }

        if (StepsFor([card]).FirstOrDefault() is not { } step)
        {
            return $"{card.Title} has no session to stop.";
        }

        // The close step first: it retires a stop handed to an earlier run, which would otherwise hold back this one, and
        // closes a session that already has its stop and has answered it.
        CloseFinishedSessions();

        if (StillHandingOver(step))
        {
            return null;
        }

        if (_stores.StopRequests.Waiting(step.SessionId) is null)
        {
            Ask(step);
        }

        if (step.Lifecycle == SessionLifecycle.Idle)
        {
            Wake(step, StopRouting.NudgeMarker);
        }

        return null;
    }

    /// <summary>A card's and a selection's Start and Stop, with the questions and marks of a project that owns what runs (1.1e AC 10 to 12).</summary>
    private CardRunCommands RunCommands => _runCommands ??= new CardRunCommands(_settings, () => Board.ProjectCards, Runner,
        (question, verb) => ConfirmProjectCard?.Invoke(question, verb) == true,
        (title, label, initial) => AskText?.Invoke(title, label, initial),
        (workstreams, trigger) => StartMany(workstreams, trigger: trigger),
        keys => BeginStop(StepsFor(Board.CardsOf(keys))))
    {
        StopProject = project => Stopper.Stop(project.OnBoard),
    };

    /// <summary>Start selected (1.1e AC 10, 11).</summary>
    private void StartSelected()
    {
        IReadOnlyList<Workstream> startable = ChosenToStart();

        RunCommands.StartSelected([.. startable.Select(card => Board.Card(card.Key)).OfType<WorkstreamCardViewModel>()], startable,
            Board.ChosenProjects);
    }

    /// <summary>Stop selected (1.1e AC 8, 10, 11).</summary>
    private void StopSelected() => RunCommands.StopSelected(Chosen(), Board.ChosenProjects);

    /// <summary>
    /// Resume or Start fresh on a card's menu, for it or the selection it is in: asked about first when a card is in a
    /// running project, as ▶ is (review of PR 2, finding 3).
    /// </summary>
    private void StartChosen(WorkstreamCardViewModel card, StartMode mode, string trigger)
    {
        List<WorkstreamCardViewModel> targets = Targets(card).Where(CanStartCard).ToList();

        if (RunCommands.Allowed(targets, "Start"))
        {
            StartMany([.. targets.Select(target => target.Workstream)], startMode: mode, chosenOnTheCard: true, trigger: trigger);
        }
    }

    /// <summary>A card's own ■ (1.1e AC 10).</summary>
    private void StopCard(object? parameter)
    {
        if (parameter is WorkstreamCardViewModel card && RunCommands.StopCard(card))
        {
            BeginStop(StepsFor([card]));
        }
    }

    /// <summary>Grouping and placing the terminal windows on the desktop.</summary>
    public ArrangeViewModel Arrange { get; } = new();

    /// <summary>Asks one workstream session to write a handoff and exit.</summary>
    public Command StopCardCommand { get; }

    /// <summary>Asks the ticked cards' running sessions to write a handoff and exit.</summary>
    public ReasonedCommand StopSelectedCommand { get; }

    /// <summary>Folds the live sessions panel away, or brings it back.</summary>
    public Command ToggleSessionsPanelCommand { get; }

    /// <summary>Whether the live sessions panel is showing. Remembered between runs.</summary>
    public bool IsSessionsPanelOpen
    {
        get => _isSessionsPanelOpen;
        set
        {
            if (Set(ref _isSessionsPanelOpen, value))
            {
                _settings.Write(_settings.Read() with { SessionsPanelCollapsed = !value });
            }
        }
    }

    private IReadOnlyDictionary<string, string> SessionNames() =>
        Sessions.Sessions
            .GroupBy(session => session.SessionId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Name, StringComparer.OrdinalIgnoreCase);

    private IReadOnlyList<StopStep> CardSteps(object? parameter) =>
        parameter is WorkstreamCardViewModel card ? StepsFor([card]) : [];

    // A selected project stops as its own ■ does: each of its cards with a session open (1.1d AC 43).
    private IReadOnlyList<StopStep> ChosenSteps() =>
        StepsFor(Board.CardsOf(Runner.StopSelected([.. Chosen().Select(card => card.Key)], [.. Board.ChosenProjects.Select(project => project.OnBoard)])));

    /// <summary>A start that never reached its tab: said on the board, and remembered for a verifier, which waits for nobody else.</summary>
    public void StartLost(string key, string text)
    {
        Warn(text);

        if (Board.Card(key) is { Workstream.Role: WorkstreamRole.Verifier })
        {
            _verifierStartFailures[key] = "Windows Terminal opened the tab but never ran the session in it; close that tab";
            RefreshStandingVerifiers();
            WireProjectChoices();
        }
    }

    /// <summary>
    /// Asks the owner whether to allow a start request, given its title and question: true allows, false refuses, null
    /// leaves it waiting. Set by the App.
    /// </summary>
    public Func<string, string, bool?>? AskStartRequest { get; set; }

    /// <summary>
    /// The owner's answer to a session's request to start a card he paused (sessions-run-the-project items 13, 14): Allow
    /// clears his pause and starts it with the session's instruction; Refuse keeps the pause; either is told to the session.
    /// </summary>
    /// <param name="requestId">The request.</param>
    /// <param name="decided">The answer pressed on its row (1.6b): true allows, false refuses; null asks in a dialog.</param>
    public void AnswerStartRequest(string requestId, bool? decided = null)
    {
        if (StartRequests.Find(requestId) is not { IsPending: true } request)
        {
            Warn("That request is no longer waiting.");

            return;
        }

        if (Board.Card(request.CardKey) is not { } card)
        {
            Warn($"{request.CardKey} is not on the board.");

            return;
        }

        string by = Board.Card(request.RequesterKey)?.Title ?? request.RequesterKey;
        string question = $"{by} wants to start {card.Title}, which you paused"
                       + (string.IsNullOrWhiteSpace(request.Reason) ? "." : $": {request.Reason.Trim()}")
                       + (string.IsNullOrWhiteSpace(request.Instruction) ? string.Empty : $"\n\nIts instruction: {request.Instruction.Trim()}");

        // The buttons say what they do, so the question does not explain Yes and No (baseline A3, G9).
        if ((decided ?? AskStartRequest?.Invoke($"Start {card.Title}, which you paused?", question)) is not { } allow)
        {
            return;
        }

        if (!allow)
        {
            string? note = AskText?.Invoke("Refuse the start", $"Why, for {by} (optional)", string.Empty);
            StartRequests.Decide(request.Id, StartRequestStatus.Refused, note);
            TellKey(request.RequesterKey, OwnerEvents.StartRefused(card.Title, note));
            Notice = $"Refused {by}'s start of {card.Title}; it stays paused.";

            return;
        }

        Workstream paused = card.Workstream;
        card.Workstream = paused.Resume();
        Board.Persist(card);

        // Allowed only once it launched; otherwise his pause is put back and the request keeps waiting (review of PR 2, finding 2).
        if (StartForSession([card.Workstream with { StartInstruction = request.Instruction }], "StartRequestAllowed") is { } notStarted)
        {
            card.Workstream = card.Workstream.WithHold(paused.Hold);
            Board.Persist(card);
            Warn($"{notStarted} Your pause stands and the request still waits.");

            return;
        }

        StartRequests.Decide(request.Id, StartRequestStatus.Allowed, null);
        _stores.CardEvents.Append(new CardEvent(_clock.UtcNow, card.Key, $"Started by {by}, allowed by you")
        {
            Kind = CardEventKind.Started, By = string.IsNullOrWhiteSpace(request.Instruction) ? null : request.RequesterKey,
            Instruction = string.IsNullOrWhiteSpace(request.Instruction) ? null : request.Instruction.Trim(),
        });
        TellKey(request.RequesterKey, OwnerEvents.StartAllowed(card.Title));
    }

    /// <summary>
    /// Ends the requests that no longer apply (item 15): the owner resumed or started the card himself, it left the
    /// requester's project, it was archived, or either card is gone; the requester is told why.
    /// </summary>
    private void LapseStartRequests()
    {
        // While the archive is showing, the board holds only archived cards, so every other card would look gone (review
        // of PR 2, finding 1).
        if (Board.ShowArchived)
        {
            return;
        }

        foreach (StartRequest request in StartRequests.Pending)
        {
            WorkstreamCardViewModel? card = Board.Card(request.CardKey);
            WorkstreamCardViewModel? requester = Board.Card(request.RequesterKey);
            string? why = StartRequestLapse.Why(card?.Workstream, card?.IsLive ?? false, requester?.Workstream);

            if (why is not null && StartRequests.Decide(request.Id, StartRequestStatus.Lapsed, why) is not null)
            {
                TellKey(request.RequesterKey, OwnerEvents.StartLapsed(card?.Title ?? request.CardKey, why));
            }
        }
    }

    /// <summary>
    /// Prepares a stop request and puts it in front of the user, one session at a time: the tab is
    /// brought to the front and the request goes on the clipboard, ready to paste and send.
    ///
    /// Theseus does not deliver it. A session takes its instructions from its user and refuses to
    /// let a peer override them, which is right - a peer that could say "stop and exit" could say
    /// anything - so a request carried by another session is declined however it is worded. Going
    /// through the session's own prompt makes it the user's instruction, which is what it is.
    ///
    /// Nothing is killed either way. The point of stopping is the handoff written on the way out,
    /// and a killed process writes nothing.
    /// </summary>
    /// <summary>
    /// How long a stop request stays worth delivering. Long enough to survive a session deep in a
    /// slow turn, short enough that one made this evening cannot interrupt tomorrow morning.
    /// </summary>
    private static readonly TimeSpan StopRequestLife = TimeSpan.FromHours(4);

    private void BeginStop(IReadOnlyList<StopStep> steps, bool keepQueued = false)
    {
        // A stop asked for alongside another action, as Clear up verifiers… asks, leaves that action's queued steps alone.
        if (!keepQueued)
        {
            _stopQueue.Clear();
        }

        if (steps.Count == 0)
        {
            return;
        }

        bool installed = HookInstallation.IsInstalled(SettingsFile());
        int asked = 0;
        int waiting = 0;
        int unreached = 0;
        int blocked = 0;
        int interrupted = 0;
        int underway = 0;
        int heldBack = 0;
        List<(string Title, StopState State)> stuck = new List<(string Title, StopState State)>();

        foreach (StopStep step in steps)
        {
            // A headless run has no console to type into: its stop is written into the run itself.
            if (Headless is { } runner && runner.Holds(step.WorkstreamKey))
            {
                TheseusLog.Information("Asked the headless run of {Workstream} to hand over and stop", step.WorkstreamKey);

                if (runner.AskToStop(step.WorkstreamKey))
                {
                    asked++;
                }
                else
                {
                    underway++;
                }

                continue;
            }

            bool alreadyAsked = _stores.StopRequests.Waiting(step.SessionId) is not null;

            bool alreadyDelivered = StillHandingOver(step);

            switch (StopRouting.For(step.Lifecycle, installed, alreadyAsked, alreadyDelivered))
            {
                case StopRoute.AlreadyDelivered:
                    TheseusLog.Information(
                        "Did not ask {Workstream} again: it has already been handed its stop", step.WorkstreamKey);

                    // A stop held back when the board opened only closes once it is agreed to (fix pass 2, G1).
                    if (_unconfirmed.Contains(step.SessionId))
                    {
                        heldBack++;
                    }
                    else if (Board.Cards.FirstOrDefault(card => string.Equals(card.Key, step.WorkstreamKey, StringComparison.OrdinalIgnoreCase)) is { } stopping
                             && StopViewOf(stopping)?.State is { } state
                             && SecondPressNotice.IsStuck(state))
                    {
                        // Its last /exit did not land, so promising a close would be wrong: say what its card says
                        // (close-step AC 10).
                        stuck.Add((stopping.Title, state));
                    }
                    else
                    {
                        underway++;
                    }

                    break;

                case StopRoute.WaitForTurnEnd:
                    Ask(step);
                    asked++;
                    break;

                case StopRoute.Interrupt:
                case StopRoute.Nudge:
                    bool cutIn = StopRouting.For(step.Lifecycle, installed, alreadyAsked) == StopRoute.Interrupt;

                    Ask(step);

                    // An idle session is woken through its console first, which takes no focus; typing into its tab is kept for
                    // when that cannot join the console, and for cutting a turn short.
                    ConsoleTypingOutcome woken = cutIn ? ConsoleTypingOutcome.NotAttached : Wake(step, StopRouting.NudgeMarker);
                    NudgeOutcome nudge = woken == ConsoleTypingOutcome.Sent ? NudgeOutcome.Sent
                        : NothingTyped(woken) ? TabNudge.Nudge(step.Pid, step.SessionName, StopRouting.NudgeMarker, cutIn)
                        : NudgeOutcome.Refused;

                    TheseusLog.Information(
                        cutIn
                            ? "Interrupted {Workstream}, which had been asked once and was still working: {Outcome}"
                            : "Nudged {Workstream}, which was idle and would otherwise never take another turn: {Outcome}",
                        step.WorkstreamKey, nudge);

                    switch (nudge)
                    {
                        case NudgeOutcome.Sent when cutIn:
                            interrupted++;
                            break;

                        case NudgeOutcome.Sent:
                            asked++;
                            break;

                        case NudgeOutcome.BlockedByElevation:
                            blocked++;
                            break;

                        default:
                            unreached++;
                            break;
                    }

                    break;

                case StopRoute.AnswerItFirst:
                    Ask(step);
                    TerminalFocus.FocusSession(step.Pid, step.SessionName);
                    waiting++;
                    break;

                case StopRoute.PasteYourself:
                    _stopQueue.Add(step);
                    break;
            }
        }

        if (_stopQueue.Count > 0)
        {
            AdvanceStop();

            return;
        }

        // The refresh runs the close step, so a session already handed over and quiet is closed on this press.
        Refresh();
        Notice = SecondPressNotice.For(stuck, Describe(asked, waiting, unreached, blocked, interrupted, underway, heldBack),
            othersDescribed: stuck.Count < steps.Count, TimeZoneInfo.Local);
    }

    /// <summary>
    /// What was actually set in motion. A session that has been asked has not yet been told: the
    /// request waits until its next turn ends, so saying it has stopped would be ahead of the facts.
    /// </summary>
    private static string Describe(int asked, int waiting, int unreached, int blocked, int interrupted, int underway = 0,
        int heldBack = 0)
    {
        if (asked == 0 && unreached == 0 && blocked == 0 && interrupted == 0 && underway == 0 && heldBack == 0)
        {
            return "Nothing to stop.";
        }

        List<string> said = new List<string>();

        if (heldBack > 0)
        {
            said.Add(heldBack == 1
                ? "That stop was held back when the board opened. Close them finishes it, with every other held-back stop."
                : $"{heldBack} of these stops were held back when the board opened. Close them finishes every held-back stop.");
        }

        if (underway == 1)
        {
            said.Add("That session already has its stop and is finishing it; it closes once it has handed over and gone quiet.");
        }
        else if (underway > 1)
        {
            said.Add($"{underway} sessions already have their stops and are finishing them; each closes once it has handed over and gone quiet.");
        }

        if (interrupted == 1)
        {
            said.Add("One session was interrupted mid-turn and handed the request.");
        }
        else if (interrupted > 1)
        {
            said.Add($"{interrupted} sessions were interrupted mid-turn and handed the request.");
        }

        if (asked == 1)
        {
            said.Add("One session will be asked to write its handoff and exit when its turn ends.");
        }
        else if (asked > 1)
        {
            said.Add($"{asked} sessions will be asked to write their handoffs and exit as their turns end.");
        }

        if (waiting > 0)
        {
            said.Add($"{waiting} of them is waiting on you first, and is now in front.");
        }

        if (unreached > 0)
        {
            said.Add($"{unreached} idle session(s) could not be typed into, so nothing has started their "
                     + "turn. The request is written and waiting: open the tab and press Enter.");
        }

        if (blocked > 0)
        {
            said.Add($"{blocked} idle session(s) are in a terminal running as administrator, which Windows "
                     + "will not let Theseus type into. The request is written: open the tab and press Enter.");
        }

        return string.Join(" ", said);
    }

    private void Ask(StopStep step)
    {
        _stores.StopRequests.Write(new PendingStopRequest(
            step.SessionId,
            step.WorkstreamKey,
            step.Title,
            step.Text,
            _clock.UtcNow,
            _clock.UtcNow.Add(StopRequestLife))
        {
            HandoffPath = step.HandoffPath,
        }, Sessions.Find(step.SessionId)?.StartedUtc);

        TheseusLog.Information("Asked {Workstream} ({SessionId}) to stop", step.WorkstreamKey, step.SessionId);

        // Only a stop delivered before the board opened is held back; one asked for now runs its course.
        if (_unconfirmed.Remove(step.SessionId))
        {
            StopsChanged();
        }
    }

    private bool StillHandingOver(StopStep step)
    {
        if (_stores.StopRequests.Delivered(step.SessionId) is not { } handed
            || Sessions.Find(step.SessionId) is not { } running
            || SessionClosing.HandedBefore(handed, running.StartedUtc))
        {
            return false;
        }

        if (!SessionClosing.IsSpent(handed, running.Status, _clock.UtcNow))
        {
            return true;
        }

        // Answered long ago and still open: left in place, it would turn away every later stop until it expired.
        if (_stores.StopRequests.Retire(step.SessionId) && !_closed.IsFinished(handed))
        {
            StopTiming.ReportUnfinished(handed, delivered: true, StopRemoval.AskedAgain, _clock.UtcNow);
        }

        return false;
    }

    private string? SettingsFile()
    {
        try
        {
            return File.Exists(_folders.HookSettings)
                ? File.ReadAllText(_folders.HookSettings)
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void AdvanceStop()
    {
        if (_stopQueue.Count == 0)
        {
            return;
        }

        StopStep step = _stopQueue[0];
        _stopQueue.RemoveAt(0);

        if (!ClipboardText.TryCopy(step.Text))
        {
            Fail("The stop request could not be put on the clipboard. The log has the reason.");

            return;
        }

        TerminalFocus.FocusSession(step.Pid, step.SessionName);

        Notice = _stopQueue.Count == 0
            ? $"Paste into {step.Title} and press Enter to stop it."
            : $"Paste into {step.Title} and press Enter, then Stop all again for the next {_stopQueue.Count}.";
    }

    private IReadOnlyList<StopStep> StepsFor(IEnumerable<WorkstreamCardViewModel> cards)
    {
        string prompt = _settings.Read().StopPrompt;
        IReadOnlyDictionary<string, string> names = SessionNames();

        return
        [
            .. cards.SelectMany(card => StopSelection
                .ForWorkstream(card.Workstream, Sessions.Snapshot, names)
                .Where(_ => Sessions.Find(card.Workstream.LastSessionId) is not null)
                .Select(target => new StopStep(
                    card.Title,
                    card.Key,
                    card.Workstream.LastSessionId!,
                    target.SessionName,
                    Sessions.Find(card.Workstream.LastSessionId)!.Pid,
                    card.Lifecycle,
                    StopRequest.For(prompt, target),
                    target.HandoffPath)))
        ];
    }

    /// <summary>
    /// What a session is doing, in one line. A workflow under way outranks the todo list: it is the
    /// larger fact about a session, and a session driving thirty agents commonly keeps no list at all.
    /// </summary>
    private string Doing(string? sessionId)
    {
        if (_stores.WorkflowActivity.Read(sessionId) is { } workflow && workflow.IsRunning(_clock.UtcNow))
        {
            return workflow.Describe;
        }

        return TodoProgress.Of(_todos.Read(sessionId)).Summary;
    }

    /// <summary>Brings every card's state into line with what is running and what ran today.</summary>
    public void SyncLifecycles() => SyncLifecycles(reading: null);

    private Func<Action> ReadLifecycles()
    {
        List<(string Key, Workstream Workstream)> cards = [.. Board.Cards.Select(card => (card.Key, card.Workstream))];
        List<string> live = [.. Board.Cards.Where(card => Sessions.Find(card.Workstream.LastSessionId) is not null).Select(card => card.Workstream.LastSessionId!)];

        return () =>
        {
            LifecycleReading reading = new(cards, live, Doing);

            return () => SyncLifecycles(reading);
        };
    }

    private void SyncLifecycles(LifecycleReading? reading)
    {
        DateTimeOffset now = _clock.UtcNow.ToLocalTime();
        IReadOnlyList<SessionRun> runs = _endings.Reconcile(_runs, Sessions.Snapshot.Live, _clock.UtcNow);
        _refreshRuns = runs;
        StartMode preferred = _settings.Read().DefaultStartMode;
        string? lastStage = Board.Stages.LastOrDefault();
        TheseusSettings reasons = _settings.Read();
        _branchGrants = reasons.ProjectBranchRules;

        // Within a refresh the projects step reads the holdout folders, off the window's thread.
        if (reading is null)
        {
            RefreshHoldouts([.. Board.Cards.Select(card => card.Workstream)]);
        }
        Questions.RemoveExcept(Sessions.Snapshot.Live.Select(session => session.SessionId), _clock.UtcNow.AddMinutes(-10),
            keepAsked: Board.Cards.Select(card => card.Workstream.LastSessionId).OfType<string>());
        Prompts.RemoveExcept(Sessions.Snapshot.Live
            .Where(session => string.Equals(session.Status, "waiting", StringComparison.OrdinalIgnoreCase))
            .Select(session => session.SessionId), _clock.UtcNow);

        foreach (WorkstreamCardViewModel card in Board.Cards)
        {
            LiveSessionViewModel? session = Sessions.Find(card.Workstream.LastSessionId);
            bool live = session is not null;
            // A question asked outright stays with its card once the session ends, so it can be answered on the board; a
            // guess is only ever of a running session (2.4e).
            OwnerQuestion? question = Questions.Read(card.Workstream.LastSessionId) is { } read && (live || !read.IsGuess) ? read : null;
            CardState state = CardLifecycle.For(card.Key, session?.Status, live, runs, now, hasOpenQuestion: question is { IsOpen: true });

            card.Question = question;
            card.Prompt = live ? Theseus.Model.Questions.PermissionPrompt.Showing(Prompts.Read(card.Workstream.LastSessionId), session?.Status, question) : null;

            if (live && card.Workstream.LastSessionId is { } registered)
            {
                _notYetRegistered.Remove(registered);
            }
            else if (card.Workstream.LastSessionId is { } launching && _notYetRegistered.TryGetValue(launching, out DateTimeOffset launchedUtc)
                     && Theseus.Model.Questions.TrustPrompt.For(launching, isRegistered: false, _launcher.InFlight.IsInFlight(card.Key),
                         Settings.FolderTrust?.NeedsFor(SessionFolders(card.Workstream)).Select(need => need.Key).ToList() ?? [],
                         launchedUtc) is { } trust)
            {
                card.Prompt = trust;
                state = state with { Lifecycle = SessionLifecycle.NeedsAttention, Since = launchedUtc };
            }
            card.MotionAllowed = _motionAllowed;
            card.Lifecycle = state.Lifecycle;
            card.LifecycleSinceUtc = state.Since;
            card.LastExitedUtc = state.LastExitedUtc;
            card.LastStartedUtc = state.LastStartedUtc;
            card.IsInLastStage = lastStage is not null && string.Equals(card.Column, lastStage, StringComparison.OrdinalIgnoreCase);
            card.StopReason = CardStopReasons.For(card, reasons.ProjectRunStates, ProjectTitle, reasons.CardsStoppedByOwner,
                Chains?.AllLinks ?? [], key => Board.Card(key)?.Title ?? key);
            card.LastRunCrashed = !live && (state.Lifecycle == SessionLifecycle.Ghost
                                            || runs.Where(run => string.Equals(run.WorkstreamKey, card.Key, StringComparison.OrdinalIgnoreCase))
                                                .MaxBy(run => run.StartedUtc)?.ExitReason == SessionExitReason.CrashedOrKilled);
            card.TodoSummary = live ? reading?.DoingOf(card.Workstream.LastSessionId) ?? Doing(card.Workstream.LastSessionId) : string.Empty;

            // A request that has been written but not yet collected is otherwise invisible, and the
            // wait can be several minutes on a long turn. Without this the board looks identical
            // whether Stop was pressed or not, which reads as the button having done nothing.
            card.StopPending = live
                               && card.Workstream.LastSessionId is { } pendingFor
                               && _stores.StopRequests.Waiting(pendingFor) is not null;
            card.RunningAs = live ? RunningAs.For(card.Title, session?.Name) : string.Empty;

            ApplyTranscript(card, live, preferred);

            // The other way to start, whichever the board prefers. Named explicitly in the log: the
            // caller's own name here would be this method's, which says nothing about the gesture.
            // The card's menu acts on the whole selection when the card is part of it, as a
            // right-click does in Explorer; otherwise on this card alone.
            card.ResumeCommand ??= _commands.Track(new Command(
                _ => StartChosen(card, StartMode.Resume, "ResumeCard"),
                _ => Targets(card).Any(target => CanStartCard(target) && target.CanResume), card));
            card.StartFreshCommand ??= _commands.Track(new Command(
                _ => StartChosen(card, StartMode.Fresh, "StartFreshCard"),
                _ => Targets(card).Any(CanStartCard), card));

            // The card's menu carries the flags and Spawn follow-on, so a visit to the details is not
            // needed for them. A context menu cannot reach the window's commands, so these are the card's.
            card.ToggleBlockedCommand ??= new Command(_ =>
            {
                bool blocked = !card.Workstream.IsBlocked;
                SetFlagsOn(Targets(card), workstream => workstream with { IsBlocked = blocked });
            });
            card.TogglePausedCommand ??= new Command(_ => SetFlags(card,
                card.Workstream.IsPaused ? card.Workstream.Resume() : card.Workstream.Pause()));
            card.ToggleReopenTomorrowCommand ??= new Command(_ =>
            {
                bool reopen = !card.Workstream.ReopenTomorrow;
                SetFlagsOn(Targets(card), workstream => workstream with { ReopenTomorrow = reopen });
            });
            card.SpawnFollowOnCommand ??= _commands.Track(new Command(
                _ => SpawnFollowOnCommand.Execute(card),
                _ => Targets(card).Count == 1 && SpawnFollowOnCommand.CanExecute(card), card));
            card.PauseCommand ??= new Command(_ => Pause(card));
            card.CloseNowCommand ??= _commands.Track(new Command(_ => CloseNow(card), _ => card.CanCloseNow, card));
            card.MenuPauseCommand ??= new Command(_ => PauseAll(Targets(card), pause: !card.IsPaused));
            card.PropertiesCommand ??= new Command(_ => ShowCard(card));
            card.VerifyWithHoldoutsCommand ??= _commands.Track(new Command(_ => VerifyWithHoldouts(card), _ => CanVerify(card), card));
            card.AddToProjectCommand ??= _commands.Track(new Command(_ => AddToProject(card),
                _ => _hasProjectsFolder && card.Workstream.Project is null && card.Workstream.Role == WorkstreamRole.None, card));
            card.RemoveFromProjectCommand ??= _commands.Track(new Command(_ => RemoveFromProject(card),
                _ => card.Workstream.Project is not null && card.Workstream.Role == WorkstreamRole.None, card));
            card.ConvertToProjectCommand ??= _commands.Track(new Command(_ => ConvertToProject(card),
                _ => _hasProjectsFolder && card.Workstream.Project is null && card.Workstream.Role == WorkstreamRole.None, card));
            card.RenameHandoffCommand ??= _commands.Track(new Command(_ => RenameHandoff(card), _ => card.HandoffRenameTo.Length > 0, card));
            card.RunInTabCommand ??= new Command(_ => RunInTabCommand.Execute(card));
            card.RunHeadlessCommand ??= new Command(_ => RunHeadlessCommand.Execute(card));
            card.RunByDefaultCommand ??= new Command(_ => RunByDefaultCommand.Execute(card));
            card.OpenInTabCommand ??= _commands.Track(new Command(_ => OpenInTabCommand.Execute(card), _ => OpenInTabCommand.CanExecute(card), card));
            card.ShowOutputCommand ??= _commands.Track(new Command(_ => ShowOutputCommand.Execute(card), _ => ShowOutputCommand.CanExecute(card), card));
            card.ResetBreakerCommand ??= _commands.Track(new Command(_ => ResetBreakerCommand.Execute(card), _ => card.IsBreakerTripped, card));
        }

        // After the lifecycles above, so a verifier that has just ended no longer stands (review of 72ec6d7).
        ArchiveClearedUp();
        RefreshStandingVerifiers();

        foreach (WorkstreamCardViewModel card in Board.Cards)
        {
            SetVerifyTexts(card);
        }

        // Every card with a transcript, live or not: which model a stopped session was on is worth
        // knowing before restarting it.
        _transcripts.Refresh([.. Board.Cards.Select(card => (card.Workstream.LastSessionId, card.IsLive))]);

        Chains?.Update();

        Dictionary<WorkstreamCardViewModel, string> handoffs = Board.Cards.ToDictionary(card => card,
            card => reading?.HandoffOf(card.Key, card.Workstream) ?? HandoffPath.For(card.Workstream));

        HashSet<string> busy = BusyCards(runs);

        ResolveSharedHandoffs(handoffs, busy);
        SyncClashes(handoffs);
        new HandoffRenameOffers(handoffs, busy).Show();
        PublishSnapshot(handoffs);
        CloseFinishedSessions();

        // An updater's turn ending, or its session ending, changes its project card's face and may ask it to stop.
        string updaters = string.Join(",", Board.Cards.Where(card => card.Workstream.Role == ProjectUpdaterCard.Role)
            .Select(card => $"{card.Key}:{card.Lifecycle}"));

        if (ReviewUpdaters(_projectReads.Current) || !string.Equals(updaters, _updaterStates, StringComparison.Ordinal))
        {
            _updaterStates = updaters;
            WireProjectChoices();
        }
    }

    /// <summary>Shows on every card what the transcripts have told the board so far.</summary>
    private void ApplyTranscripts()
    {
        StartMode preferred = _settings.Read().DefaultStartMode;

        foreach (WorkstreamCardViewModel card in Board.Cards)
        {
            ApplyTranscript(card, card.IsLive, preferred);
        }
    }

    // The restart cost is only for a card that is offering Restart: there is nothing to say about a
    // session that is already running.
    private void ApplyTranscript(WorkstreamCardViewModel card, bool live, StartMode preferred)
    {
        TranscriptFact fact = _transcripts.Known(card.Workstream.LastSessionId);
        Services.TranscriptTail.Measurement measured = live ? default : fact.Measured;

        card.CanResume = measured.TotalBytes > 0;
        card.ResumeTooltip = Theseus.Model.Domain.RestartCost.Tooltip(measured.TailBytes, measured.TotalBytes);
        card.RestartCost = live
            ? string.Empty
            : StartModeChoice.Tooltip(preferred, card.CanResume, card.ResumeTooltip, card.Workstream.Role);
        card.Model = fact.Model ?? string.Empty;
    }

    /// <summary>
    /// Types /exit into any session that was asked to stop, has written its handover, and has gone
    /// quiet — the last step of stopping, which no session can take for itself.
    ///
    /// Nothing is killed. A killed process writes nothing, which is the whole reason stopping exists;
    /// this types what a person would type, and the session exits the ordinary way, which lets the
    /// launcher finish and the tab close on its own. It is typed into the session's own console, which
    /// takes no focus; typing into its tab, which refuses unless focus is in a terminal buffer, is kept
    /// for when that console cannot be joined.
    /// </summary>
    private void CloseFinishedSessions()
    {
        DateTimeOffset now = _clock.UtcNow;
        List<DateTimeOffset> waiting = new List<DateTimeOffset>();

        EndFinishedCards(now, waiting);
        ResumeAfterTransportErrors(now, waiting);

        foreach (WorkstreamCardViewModel card in Board.Cards)
        {
            if (CloseOne(card, now) is { Verdict: CloseVerdict.Wait, QuietEndsUtc: { } quietEnds })
            {
                waiting.Add(quietEnds);
            }
        }

        ArmCloseRecheck(CloseRecheck.Next(waiting));
        SyncStopStates();
    }

    /// <summary>The close step for one card: retires, closes, or says when it should be looked at again.</summary>
    private CloseDecision CloseOne(WorkstreamCardViewModel card, DateTimeOffset now)
    {
        if (card.Workstream.LastSessionId is not { } sessionId
            || Sessions.Find(sessionId) is not { } session
            || _unconfirmed.Contains(sessionId)
            || Headless?.Holds(card.Key) == true)
        {
            return new CloseDecision(CloseVerdict.Skip);
        }

        PendingStopRequest? delivered = _stores.StopRequests.Delivered(sessionId);
        DateTimeOffset? handoffWritten = StopTiming.HandoffWrittenUtc(delivered?.HandoffPath);
        CloseDecision decision = SessionClosing.Decide(delivered, session.StartedUtc, handoffWritten, session.Status,
            session.StatusSinceUtc, now, _closed.AlreadyTyped(delivered));

        if (decision.Verdict == CloseVerdict.Retire)
        {
            if (_stores.StopRequests.Retire(sessionId) && !_closed.IsFinished(delivered))
            {
                StopTiming.ReportUnfinished(delivered!, delivered: true, StopRemoval.NewerSession, _clock.UtcNow);
            }

            TheseusLog.Information(
                "Retired the stop request for {Workstream}: it was handed to an earlier run of the session, not the one running now",
                card.Key);

            return decision;
        }

        if (decision.Verdict != CloseVerdict.Close)
        {
            return decision;
        }

        _closed.Typed(delivered!);

        ConsoleTypingOutcome typed = ConsoleTyping.TypeLine(session.Pid, SessionClosing.ExitCommand);
        NudgeOutcome outcome = typed == ConsoleTypingOutcome.Sent ? NudgeOutcome.Sent
            : NothingTyped(typed) ? TabNudge.Nudge(session.Pid, session.Name, SessionClosing.ExitCommand)
            : NudgeOutcome.Refused;

        _closed.Attempted(delivered!, new ExitAttempt(ExitResults.From(outcome), _clock.UtcNow));

        // The request is finished with the moment the exit is typed, and is taken off disk here
        // rather than left to expire. `_closed` above only stops a second attempt inside this
        // process; it is empty again in the next one, so a request left lying about was acted on
        // by every Theseus that started for the next four hours. On 2026-09-02 that closed this
        // very session twice, hours apart, the second time long after it had been resumed.
        //
        // A request whose keystrokes never landed is deliberately left alone: nothing was told to
        // exit, so there is still something to do, and Sweep expires it if that never happens.
        if (outcome == NudgeOutcome.Sent)
        {
            _stores.StopRequests.Retire(sessionId);
            StopTiming.ReportFinished(delivered!, handoffWritten, _clock.UtcNow);
            _stores.CardEvents.Append(new CardEvent(_clock.UtcNow, card.Key, "Handed over, and /exit typed: its tab is closing") { Kind = CardEventKind.Stopped });

            // The one ending Theseus can be certain of, recorded at the moment it is caused.
            // Nothing else was recording it: the reconcile only writes an ending when a session
            // it watched vanishes, and files it as a crash. Of 168 endings in the log, 134 said
            // CrashedOrKilled and 11 ClosedCleanly, and the six sessions stopped on the evening
            // of 2026-09-03 had no ending at all - which is what let the day report credit a
            // resumed session with the days it had been dead.
            if (_runs.Read()
                    .Where(run => run.EndedUtc is null
                                  && string.Equals(run.ClaudeSessionId, sessionId, StringComparison.OrdinalIgnoreCase))
                    .MaxBy(run => run.StartedUtc) is { } open)
            {
                _runs.AppendEnd(new RunEnd(open.Id, _clock.UtcNow, null, SessionExitReason.ClosedCleanly));
            }
        }

        TheseusLog.Information(
            "Closing {Workstream}, which was asked to stop and has handed over: {Outcome}",
            card.Key, outcome);

        return decision;
    }

    /// <summary>
    /// Runs the close step again at the given moment, or cancels the run when nothing is waiting. One timer, re-armed
    /// on every pass for the earliest waiting session, and running the close step only: a full refresh has taken
    /// seconds on this machine (close-step AC 1 to 3).
    /// </summary>
    private void ArmCloseRecheck(DateTimeOffset? when)
    {
        if (when is not { } due)
        {
            _closeRecheck?.Stop();

            return;
        }

        if (_closeRecheck is null)
        {
            _closeRecheck = new DispatcherTimer(DispatcherPriority.Background);
            _closeRecheck.Tick += (_, _) =>
            {
                _closeRecheck.Stop();

                // The sessions are re-read first: the snapshot from the last refresh can be about 20 s old, and a
                // session that left idle since would still look idle (close-step review S1).
                Sessions.Refresh();
                CloseFinishedSessions();
            };
        }

        TimeSpan delay = due - _clock.UtcNow;

        _closeRecheck.Stop();
        _closeRecheck.Interval = delay > TimeSpan.Zero ? delay : TimeSpan.Zero;
        _closeRecheck.Start();
    }

    /// <summary>Tells each card whether a stop is under way for it, how far it has got, and whether Close now is offered.</summary>
    private void SyncStopStates()
    {
        foreach (WorkstreamCardViewModel card in Board.Cards)
        {
            StopView? view = StopViewOf(card);

            card.IsStopping = view?.State is not null;
            card.StopTooltip = view is null ? string.Empty : StopStageText.For(view, TimeZoneInfo.Local);
            card.CanCloseNow = view?.CanCloseNow == true;
        }

        _commands.RaiseAll();
    }

    private StopView? StopViewOf(WorkstreamCardViewModel card)
    {
        if (card.Workstream.LastSessionId is not { } sessionId || Sessions.Find(sessionId) is not { } session)
        {
            return null;
        }

        PendingStopRequest? delivered = _stores.StopRequests.Delivered(sessionId);

        return StopView.Of(_stores.StopRequests.Waiting(sessionId), delivered, StopTiming.HandoffWrittenUtc(delivered?.HandoffPath),
            _closed, sessionId, session.StartedUtc, _unconfirmed.Contains(sessionId));
    }

    /// <summary>
    /// The owner pressed Close now: one more attempt at /exit, made only if the session is ready to close at this
    /// moment. Otherwise nothing is typed and nothing will retry it later on its own (close-step AC 9).
    /// </summary>
    private void CloseNow(WorkstreamCardViewModel card)
    {
        if (card.Workstream.LastSessionId is not { } sessionId
            || _stores.StopRequests.Delivered(sessionId) is not { } delivered)
        {
            return;
        }

        // Read fresh, as on the timer: the press may come long after the last refresh (close-step review S1).
        Sessions.Refresh();

        if (_closed.TryCloseNow(delivered, () => CloseOne(card, _clock.UtcNow)) is { Verdict: not CloseVerdict.Close } decision)
        {
            Warn(CloseNowText.NotClosed(card.Title, decision.Verdict));
        }

        SyncStopStates();
    }

    /// <summary>The cards whose sessions are running or being started, read once per refresh (AC 3).</summary>
    private HashSet<string> BusyCards(IReadOnlyList<SessionRun>? refreshRuns = null)
    {
        IReadOnlyList<SessionRun> runs = refreshRuns ?? _runs.Read();
        DateTimeOffset now = _clock.UtcNow;

        return Board.Cards
            .Where(card => HandoffBusy.Of(card.Key, card.IsLive, runs, now))
            .Select(card => card.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The cards the user has ticked. This is the only thing a bulk Start or Stop looks at: there is
    /// no rule about which column is safe, because there is nothing left to guess.
    /// </summary>
    /// <summary>
    /// The cards whose unfinished stop is waiting on an answer, and whose session is still there to
    /// act on. A request for a session that has since gone is not worth asking about.
    /// </summary>
    private IReadOnlyList<WorkstreamCardViewModel> UnconfirmedStops() =>
    [
        .. Board.Cards.Where(card =>
            card.Workstream.LastSessionId is { } id
            && _unconfirmed.Contains(id)
            && Sessions.Find(id) is not null)
    ];

    /// <summary>Lets the held-back stops run their course, which closes those sessions.</summary>
    private void ConfirmStops()
    {
        int count = UnconfirmedStops().Count;

        _unconfirmed.Clear();
        StopsChanged();
        Notice = count == 1 ? "Closing the session that was asked to stop." : $"Closing {count} sessions.";
        CloseFinishedSessions();
    }

    /// <summary>
    /// Drops the held-back stops. The requests go from disk as well, or the same question would be
    /// asked again on the next launch and the answer would count for nothing.
    /// </summary>
    private void AbandonStops()
    {
        int count = UnconfirmedStops().Count;

        foreach (string sessionId in _unconfirmed)
        {
            PendingStopRequest? handed = _stores.StopRequests.Delivered(sessionId);

            if (_stores.StopRequests.Retire(sessionId) && handed is not null)
            {
                StopTiming.ReportUnfinished(handed, delivered: true, StopRemoval.Declined, _clock.UtcNow);
            }
        }

        _unconfirmed.Clear();
        StopsChanged();
        Notice = count == 1 ? "Left it running." : $"Left {count} sessions running.";
    }

    private void StopsChanged()
    {
        Raise(nameof(HasUnconfirmedStops));
        Raise(nameof(UnconfirmedStopsSummary));
    }

    private void InputsChanged()
    {
        Raise(nameof(HasHeldForInputs));
        Raise(nameof(HeldForInputsSummary));
    }

    /// <summary>
    /// Which of these already have a tab of their own name with nothing running in it.
    ///
    /// Reading every terminal's tab titles is a UI Automation walk, measured at 120–340ms on Nigel's
    /// machine — cheap enough for a Start press, and paid once for the whole batch rather than per
    /// workstream. A terminal running elevated cannot be read at all, so this finds what it can.
    /// </summary>
    private IReadOnlyList<Workstream> Abandoned(IReadOnlyList<Workstream> workstreams)
    {
        try
        {
            List<string> titles = TerminalWindows.All()
                .SelectMany(window => window.Tabs)
                .ToList();

            HashSet<string> starting = workstreams.Select(workstream => workstream.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            List<string> occupied = Board.Cards
                .Where(card => card.IsLive && !starting.Contains(card.Key))
                .Select(card => card.Title)
                .ToList();

            return AbandonedTabs.Among(workstreams, titles, Sessions.Snapshot, occupied);
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            TheseusLog.Debug("The terminal's tabs could not be read before starting: {Reason}", exception.Message);

            return [];
        }
    }

    private IReadOnlyList<Workstream> ChosenToStart() =>
        StartSelection.ForCards(
            [.. Chosen().Select(card => card.Workstream)], [.. Board.Stages], Sessions.Snapshot);

    private bool CanStartCard(object? parameter) =>
        parameter is WorkstreamCardViewModel card
        && _launcher.CanLaunch
        && StartSelection.IsEligible(card.Workstream, Sessions.Snapshot);

    /// <summary>A card's own ▶ (1.1e AC 10, 12): see <see cref="CardRunCommands.StartCard"/>.</summary>
    private void StartCard(object? parameter)
    {
        if (parameter is WorkstreamCardViewModel card)
        {
            RunCommands.StartCard(card);
        }
    }

    /// <summary>
    /// Starts what was asked for. Anything that already has a tab of its own name with nothing running in it starts too,
    /// and the board says so: a second tab beside an abandoned one surprised Nigel, and asking first made
    /// every Start two presses.
    /// </summary>
    private void StartMany(IReadOnlyList<Workstream> workstreams,
        StartMode? startMode = null, bool evenIfWaiting = false, bool chosenOnTheCard = false, bool explain = true,
        [System.Runtime.CompilerServices.CallerMemberName] string trigger = "")
    {
        // Which gesture asked, recorded before anything can go wrong with it. There are four callers
        // — a card's own button, Start selected, Start without inputs, and creating a workstream — and
        // when one press produced two launches nothing said whether one caller had run
        // twice or two callers had each run once. Those want different fixes.
        TheseusLog.Information("{Trigger} asked to start {Count} workstream(s) ({StartMode}): {Keys}",
            trigger, workstreams.Count, startMode?.ToString() ?? "board default", string.Join(", ", workstreams.Select(workstream => workstream.Key)));

        if (_launcher.Impediment is { } impediment)
        {
            Warn(impediment);

            return;
        }

        // A closed project starts nothing until the owner reopens it, whoever asks: a duty, a check, a session or a press.
        TheseusSettings settingsNow = _settings.Read();

        if (workstreams.Where(workstream => ProjectClosures.Holds(settingsNow, workstream)).ToList() is { Count: > 0 } held)
        {
            TheseusLog.Information("{Trigger}: not started, their project is closed: {Keys}", trigger, string.Join(", ", held.Select(workstream => workstream.Key)));
            Warn($"Not started: {string.Join(", ", held.Select(workstream => workstream.Title))}. Its project is closed: reopen it from Archived on the board first.");
            workstreams = [.. workstreams.Except(held)];

            if (workstreams.Count == 0)
            {
                return;
            }
        }

        if (FlaggedStart.Among(workstreams) is { Count: > 0 } flagged)
        {
            int others = workstreams.Count - flagged.Count;
            bool? answer = ConfirmFlaggedStart is { } confirm
                ? confirm(FlaggedStart.Question(flagged, others), others > 0)
                : false;

            TheseusLog.Information("Asked whether {Count} paused or blocked workstream(s) should start: {Answer}",
                flagged.Count, answer?.ToString() ?? "cancelled");

            if (answer is null)
            {
                return;
            }

            if (answer == true)
            {
                foreach (Workstream workstream in flagged)
                {
                    if (Board.Card(workstream.Key) is { } card)
                    {
                        card.Workstream = FlaggedStart.Cleared(card.Workstream);
                        Board.Persist(card);
                    }
                }

                workstreams = [.. workstreams.Select(workstream =>
                    flagged.Contains(workstream) ? FlaggedStart.Cleared(workstream) : workstream)];
            }
            else
            {
                workstreams = [.. workstreams.Except(flagged)];

                if (workstreams.Count == 0)
                {
                    return;
                }
            }
        }

        // Asked about before anything else: a card still waiting on an input has nothing to read, and
        // is asked about whether one card was pressed or a whole selection.
        if (!evenIfWaiting && Chains?.Waiting(workstreams) is { Count: > 0 } waiting)
        {
            _heldForInputs = waiting;
            _heldForInputsMode = startMode;
            _heldForInputsChosenOnTheCard = chosenOnTheCard;
            InputsChanged();

            workstreams = [.. workstreams.Except(waiting)];

            if (workstreams.Count == 0)
            {
                return;
            }
        }

        // One press opens the tab: a tab already open under the same name
        // with nothing running in it is said on the board, not asked about first.
        IReadOnlyList<Workstream> withOldTabs = Abandoned(workstreams);

        List<string> started = new List<string>();
        HashSet<string> startedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> startedFolders = new List<string>();
        List<string> refusals = new List<string>();
        List<(StartBlock Block, Workstream Asked)> blocks = new List<(StartBlock Block, Workstream Asked)>();
        List<string> worktreeNotes = new List<string>();

        foreach (Workstream candidate in workstreams)
        {
            if (WithWorktrees(AimedWriter(Board.Pin(candidate)), refusals, worktreeNotes) is not { } workstream)
            {
                continue;
            }

            // What the owner's board actions told its last session, still waiting, is given with this start instead, so it
            // is neither lost nor told twice (review of PR 6, finding 3).
            string? previousSession = workstream.LastSessionId;
            string? tookTell = Tells.TakeForStart(workstream.LastSessionId, _clock.UtcNow);

            if (tookTell is { } waitingTell)
            {
                workstream = workstream with
                {
                    StartInstruction = string.IsNullOrWhiteSpace(workstream.StartInstruction)
                        ? waitingTell
                        : $"{workstream.StartInstruction}{Environment.NewLine}{Environment.NewLine}{waitingTell}",
                };
            }

            // The base folders' records are checked before the tab opens, so a card under one is not asked (objective 1.3f).
            if (Settings.FolderTrust?.Keep() is { } kept && (kept.Trusted.Count > 0 || kept.Failure is not null))
            {
                worktreeNotes.Add(kept.Failure ?? $"Trusted {string.Join(", ", kept.Trusted)} in Claude Code.");
            }

            if (_launcher.Launch(workstream, _plans.PathFor(workstream.Key), startMode, chosenOnTheCard: chosenOnTheCard) is not { } sessionId)
            {
                if (_launcher.LastRefusal is { } refusal)
                {
                    refusals.Add(refusal);
                    RefusedToStart(workstream, refusal);
                }

                if (_launcher.LastBlock is { } block)
                {
                    blocks.Add((block, workstream));
                }

                // What it was to be told goes back to wait for its next start, so a start that fails loses no answer (2.4e).
                if (tookTell is not null)
                {
                    Tells.Queue(workstream.Key, workstream.Title, previousSession, tookTell, _clock.UtcNow);
                }

                continue;
            }

            // An answer given on the board went with this start: its wait clears (2.4e).
            if (tookTell is not null)
            {
                Questions.ClearAnswered(previousSession);
            }

            // Starting a workstream withdraws any request to stop it. A resumed session keeps its
            // identifier, so a request nobody collected outlives the session it was meant for and is
            // handed to the next one on its opening prompt - told to write a handoff and exit before
            // it has done anything at all.
            PendingStopRequest? undelivered = _stores.StopRequests.Waiting(sessionId);

            if (_stores.StopRequests.Cancel(sessionId))
            {
                TheseusLog.Information(
                    "Withdrew the stop request for {Workstream}, which is being started again", workstream.Key);

                if (undelivered is not null)
                {
                    StopTiming.ReportUnfinished(undelivered, delivered: false, StopRemoval.StartedAgain, _clock.UtcNow);
                }
            }

            // A request already handed over is finished with too. On 2026-10-07 a workstream was asked
            // to stop, handed over, and was never closed; Nigel restarted it, and because the resumed
            // session kept the same identifier, the delivered request was still on disk. Two minutes
            // later the close step found it idle with a fresh handoff and typed /exit into the new one.
            PendingStopRequest? handed = _stores.StopRequests.Delivered(sessionId);

            if (_stores.StopRequests.Retire(sessionId))
            {
                TheseusLog.Information(
                    "Retired the delivered stop request for {Workstream}, which is being started again", workstream.Key);

                if (handed is not null && !_closed.IsFinished(handed))
                {
                    StopTiming.ReportUnfinished(handed, delivered: true, StopRemoval.StartedAgain, _clock.UtcNow);
                }
            }

            Remember(workstream, sessionId);
            _notYetRegistered[sessionId] = _clock.UtcNow;
            _verifierStartFailures.Remove(workstream.Key);
            RunCommands.Started(workstream.Key);
            started.Add(workstream.Title);
            startedKeys.Add(workstream.Key);
            ForgetRefusedStart(workstream.Key);
            startedFolders.AddRange(SessionFolders(workstream));
        }

        List<string> untrusted = Settings.FolderTrust?.NeedsFor(startedFolders).Select(need => need.Key).ToList() ?? [];
        List<string> oldTabs = withOldTabs.Where(workstream => startedKeys.Contains(workstream.Key)).Select(workstream => workstream.Title).ToList();
        string said = string.Join(" ", new[]
        {
            StartNotice.For(started, refusals), worktreeNotes.Count == 0 ? null : string.Join(" ", worktreeNotes),
            StartNotice.OldTabLine(oldTabs), StartNotice.TrustLine(untrusted),
        }.OfType<string>());

        // A refused start is a warning, kept on Waiting for you too, so it is not lost under the next notice.
        if (refusals.Count > 0)
        {
            Warn(said);
        }
        else
        {
            Notice = said;
        }

        Refresh();

        if (explain)
        {
            ExplainBlocked(blocks, startMode, evenIfWaiting, chosenOnTheCard);
        }
    }

    /// <summary>
    /// Asks whether to reset a breaker and start, with the reason, and starts what it resets. Set by the
    /// app; without it a refused start is explained with <see cref="ExplainRefusal"/>.
    /// </summary>
    public Func<string, string, string, bool>? AskRefusedStart { get; set; }

    // A start a breaker or limit refused says so at once where it was pressed, with what clears it: it was
    // only a log Warning and Nigel saw "Start again did not do anything".
    private void ExplainBlocked(IReadOnlyList<(StartBlock Block, Workstream Asked)> blocks, StartMode? startMode, bool evenIfWaiting,
        bool chosenOnTheCard)
    {
        if (RefusedStart.For([.. blocks.Select(blocked => blocked.Block)]) is not { } refused)
        {
            return;
        }

        if (refused.Action is not { } action || AskRefusedStart is not { } ask)
        {
            Refuse(refused.Title, refused.Text);

            return;
        }

        if (ask(refused.Title, refused.Text, action))
        {
            ResetBreakers(refused.BreakerKeys);

            // The card as reset, with what the refused start carried: an accepted spec's tell, or a tell already taken for it.
            List<Workstream> again = blocks
                .Where(blocked => refused.BreakerKeys.Contains(blocked.Block.Key, StringComparer.OrdinalIgnoreCase))
                .Select(blocked => Board.Card(blocked.Block.Key) is { } card
                    ? card.Workstream with { StartInstruction = blocked.Asked.StartInstruction }
                    : null)
                .OfType<Workstream>()
                .ToList();
            StartMany(again, startMode, evenIfWaiting, chosenOnTheCard, trigger: "ResetBreakerAndStart");
        }
    }

    // The folders a session starts in or adds, which Claude Code asks the owner to trust, as the launch arranges them.
    private IEnumerable<string> SessionFolders(Workstream workstream)
    {
        Workstream arranged = Theseus.Model.Launching.StartFolders.Arrange(workstream, _settings.Read().WorktreesFolder, null, TranscriptLocator.ProjectsRoot).Workstream;

        return new[] { arranged.WorkingDirectory }.Concat(arranged.AddDirectories);
    }

    private void Remember(Workstream workstream, string sessionId)
    {
        Board.RememberSession(workstream.Key, sessionId);

        if (_plans.TryRead(workstream.Key) is { } plan)
        {
            _plans.Write(workstream.Key, plan with { ResumeSessionId = sessionId });
        }
    }

    /// <summary>
    /// Offers every workstream as an adoption target on every live session. Building the commands
    /// here means a target already knows both halves of the pairing, so the menu item is one click
    /// with nothing selected beforehand.
    /// </summary>
    /// <summary>
    /// Offers back a session running for a workstream the board stopped following. Restarting a
    /// session outside Theseus gives it a new identifier, and the card then reads as finished
    /// indefinitely — the one state a card can be plainly wrong in. Nothing is reattached without
    /// being asked: the offer is made on the card and taken by a click.
    /// </summary>
    private void OfferLostSessions(IReadOnlyList<WorkstreamCardViewModel> cards)
    {
        Dictionary<string, LostSession> lost = LostSessions.Find(Workstreams(), Sessions.Snapshot.Live)
            .ToDictionary(entry => entry.WorkstreamKey, StringComparer.OrdinalIgnoreCase);

        foreach (WorkstreamCardViewModel card in cards)
        {
            if (!lost.TryGetValue(card.Key, out LostSession? found))
            {
                card.LostSessionName = string.Empty;
                card.AdoptLostCommand = null;

                continue;
            }

            WorkstreamCardViewModel target = card;

            card.LostSessionName = found.SessionName;
            card.AdoptLostCommand = new Command(_ =>
            {
                if (Sessions.Find(found.SessionId) is { } session)
                {
                    Adopt(session, target);
                }
            });
        }
    }

    private void WireAdoption()
    {
        List<WorkstreamCardViewModel> cards = Board.Cards.ToList();

        OfferLostSessions(cards);

        foreach (LiveSessionViewModel session in Sessions.Sessions)
        {
            session.AdoptTargets.Clear();
            session.IsAdopted = cards.Any(card => string.Equals(
                card.Workstream.LastSessionId, session.SessionId, StringComparison.OrdinalIgnoreCase));

            LiveSessionViewModel running = session;

            session.AdoptTargets.Add(new AdoptTarget(
                "New workstream from this session",
                new Command(_ => CreateFrom(running))));

            foreach (WorkstreamCardViewModel? card in cards)
            {
                WorkstreamCardViewModel target = card;

                session.AdoptTargets.Add(new AdoptTarget(
                    card.Title,
                    new Command(_ => Adopt(running, target))));
            }
        }
    }

    /// <summary>
    /// Creates a workstream around a session that is already running, and adopts it. The colour is
    /// allocated rather than chosen: it is the first colour this application has ever picked, since
    /// every workstream so far arrived with one from its plan file.
    /// </summary>
    private void CreateFrom(LiveSessionViewModel session)
    {
        IReadOnlyList<string> taken = [.. _plans.Keys(), .. Chains?.TakenKeys ?? []];
        string key = WorkstreamKey.Unique(session.Name, taken);

        List<string> inUse = taken
            .Select(existing => _plans.TryRead(existing)?.Color)
            .Where(colour => !string.IsNullOrWhiteSpace(colour))
            .Select(colour => colour!)
            .ToList();

        string colour = _colours.Allocate(new ColourAllocationState(inUse, []));

        int order = taken.Count + 1;
        SessionPlan plan = new SessionPlan(order, session.Name, colour, session.WorkingDirectory, [],
            session.SessionId, _clock.UtcNow.ToLocalTime().ToString("s"),
            $"Continue the {session.Name} work. Read the session's own notes before changing anything.");

        _plans.Write(key, plan);

        Refresh();

        Notice = $"Created {session.Name} and adopted the running session.";
    }

    private void Adopt(LiveSessionViewModel session, WorkstreamCardViewModel card)
    {
        Remember(card.Workstream, session.SessionId);
        Notice = $"{card.Title} now follows {session.Name} (pid {session.Pid}).";
        Refresh();
    }

    private bool CanFocusCard(object? parameter) =>
        parameter is WorkstreamCardViewModel card
        && (Sessions.Find(card.Workstream.LastSessionId) is not null
            || (card.Workstream.LastSessionId is { } launching && _notYetRegistered.ContainsKey(launching) && _launcher.InFlight.IsInFlight(card.Key)));

    private void FocusCard(object? parameter)
    {
        if (parameter is not WorkstreamCardViewModel card)
        {
            return;
        }

        // A tab at Claude Code's folder trust question has no session in the registry yet; Theseus titled the tab itself.
        if (Sessions.Find(card.Workstream.LastSessionId) is not { } session)
        {
            if (card.Workstream.LastSessionId is { } launching && _notYetRegistered.ContainsKey(launching)
                && _launcher.InFlight.IsInFlight(card.Key))
            {
                SayFocus(TerminalFocus.FocusSession(0, card.Title), card.Title);
            }

            return;
        }

        SayFocus(TerminalFocus.FocusSession(session.Pid, session.Name), card.Title);
    }

    /// <summary>
    /// Says what the focus actually achieved. Landing on the window but not the tab is the normal
    /// outcome for a session Theseus did not launch, and saying so beats leaving the operator to
    /// wonder why the wrong tab is showing.
    /// </summary>
    private void SayFocus(FocusOutcome outcome, string title) =>
        SetNotice(outcome == FocusOutcome.TabSelected ? NoticeSeverity.Information : NoticeSeverity.Warning, Describe(outcome, title));

    private static string Describe(FocusOutcome outcome, string title) => outcome switch
    {
        FocusOutcome.TabSelected => $"Focused {title}.",
        FocusOutcome.WindowOnly =>
            $"Found the terminal, but not which tab {title} is in — only sessions Theseus started can be pinpointed.",
        _ => $"No terminal window found for {title}.",
    };
}
