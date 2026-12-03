using System.IO;
using System.Globalization;
using System.Windows.Threading;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Duties;
using Theseus.Model.Projects;
using Theseus.Model.Settings;
using Theseus.Model.Terminal;

namespace Theseus.App.ViewModels;

/// <summary>
/// Duties and the overnight queue on the board: a timer and every board refresh look at each duty, give the card its run
/// in the way its state allows, and keep every run, wait, skip and end in the card's History and the Theseus log.
/// </summary>
public sealed partial class ShellViewModel
{
    private static readonly TimeSpan DutyLook = TimeSpan.FromSeconds(30);
    private DutyBook? _duties;
    private DispatcherTimer? _dutyTimer;
    private bool _dutyTicking;
    private IReadOnlyList<QueueCandidate> _queueCandidates = [];
    private readonly QueueReasons _queueReasons = new();
    private bool? _queueOn;

    /// <summary>The board's duties, set once at start-up; the timer starts with it.</summary>
    public DutyBook? Duties
    {
        get => _duties;
        set
        {
            _duties = value;

            if (value is null || _dutyTimer is not null)
            {
                return;
            }

            _dutyTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = DutyLook };
            _dutyTimer.Tick += (_, _) => TickDuties();
            _dutyTimer.Start();
            value.Changed += (_, _) => _dispatcher.Post(ShowDuties);
        }
    }

    /// <summary>Shows the duties checklist; set by the app.</summary>
    public Action<DutiesViewModel>? ShowDutiesWindow { get; set; }

    /// <summary>Opens the duty dialog, true once OK saved it; set by the app.</summary>
    public Func<DutyEditViewModel, bool>? AskDuty { get; set; }

    /// <summary>Asks before deleting duties, true to delete; set by the app.</summary>
    public Func<string, bool>? ConfirmDutyDelete { get; set; }

    /// <summary>Tools › Duties…: every duty on the board.</summary>
    public Command OpenDutiesCommand => _openDuties ??= _commands.Track(new Command(_ => OpenDuties("the board", _ => true, null),
        _ => _duties is not null, this));

    private Command? _openDuties;

    /// <summary>Opens the duties checklist over the duties <paramref name="shows"/> picks.</summary>
    private void OpenDuties(string scope, Func<Duty, bool> shows, string? card)
    {
        if (_duties is not { } book || ShowDutiesWindow is null)
        {
            return;
        }

        IReadOnlyList<(string Key, string Title)> cards = [.. Board.Cards
            .Where(each => !each.Workstream.IsArchived && (card is null || string.Equals(each.Key, card, StringComparison.OrdinalIgnoreCase)))
            .Select(each => (each.Key, each.Title))
            .OrderBy(each => each.Title, StringComparer.CurrentCultureIgnoreCase)];
        DutiesActions actions = new DutiesActions(book, TitleOf, RecordDutyEvent, model => AskDuty?.Invoke(model) == true,
            text => ConfirmDutyDelete?.Invoke(text) == true, cards, TickDuties,
            (key, name) => [.. _stores.CardEvents.For(key)
                .Where(each => each.Text.StartsWith($"Duty \"{name}\"", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(each => each.AtUtc)
                .Take(20)
                .Select(each => $"{each.AtUtc.ToLocalTime().ToString("ddd HH:mm", CultureInfo.InvariantCulture)}  {each.Text}")]);

        ShowDutiesWindow(new DutiesViewModel(actions, scope, shows, card));
    }

    /// <summary>Keeps a change to a card's duties in its History and in the log, as an MCP call or a window makes it.</summary>
    public void RecordDutyEvent(string card, string text)
    {
        _stores.CardEvents.Append(new CardEvent(_clock.UtcNow, card, text) { Kind = CardEventKind.Duty });
        TheseusLog.Information("Duty on {Card}: {What}", card, text);
    }

    /// <summary>
    /// Looks at every duty and the queue once: follows each run in flight to its outcome, then runs, waits, skips or ends
    /// each due duty, then resumes the cards the queue chooses.
    /// </summary>
    public void TickDuties()
    {
        if (_duties is not { } book || _dutyTicking)
        {
            return;
        }

        _dutyTicking = true;

        try
        {
            TheseusSettings board = _settings.Read();
            DutySettings settings = board.Duties;
            Dictionary<string, DutyCard> cards = Board.Cards.ToDictionary(card => card.Key, card => DutyCardOf(card, board), StringComparer.OrdinalIgnoreCase);

            FollowRuns(book, cards, settings.FailureLimit);

            // A card given a run in this look is busy for the rest of it: a second duty, or the queue, waits for the next.
            // So is one whose run was given at an earlier look and not yet taken up: it is still about to start that turn.
            HashSet<string> given = book.Live.Where(duty => duty.State is { DeliveredUtc: not null, SeenWorking: false })
                .Select(duty => duty.Card).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (DutyDecision decision in DutyScheduler.Decide(book.Live, cards, settings, _clock.UtcNow, TimeZoneInfo.Local, CriterionTicked))
            {
                if (decision.Action == DutyAction.Run && !given.Add(decision.Duty.Card))
                {
                    Act(book, decision with { Action = DutyAction.Wait, Reason = "card busy" });
                    continue;
                }

                Act(book, decision);
            }

            ResumeFromQueue(book, board, cards, given);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            TheseusLog.Error(exception, "Looking at the duties failed; they are looked at again in {Seconds}s", DutyLook.TotalSeconds);
        }
        finally
        {
            _dutyTicking = false;
            ShowDuties();
        }
    }

    /// <inheritdoc />
    public DutyDelivery Deliver(string card, DutyRunReason reason, string instruction)
    {
        if (Board.Card(card) is not { } target)
        {
            return DutyDelivery.Failed("its card is not on the board");
        }

        if (target.IsLive)
        {
            return HandInFromTheseus(target, instruction) is { } refusal
                ? DutyDelivery.Failed(refusal)
                : DutyDelivery.Delivered("handed in");
        }

        if (reason == DutyRunReason.Queue)
        {
            return DutyDelivery.Failed("its session is not open, and the queue never starts a card");
        }

        const string trigger = "Duty";

        return StartForSession([target.Workstream with { StartInstruction = instruction }], trigger) is { } notStarted
            ? DutyDelivery.Failed(notStarted)
            : DutyDelivery.Delivered("started");
    }

    private void FollowRuns(DutyBook book, IReadOnlyDictionary<string, DutyCard> cards, int failureLimit)
    {
        foreach (Duty? duty in book.Live.Where(duty => duty.State.DeliveredUtc is not null))
        {
            (DutyOutcome? outcome, string? detail, bool seen) = DutyScheduler.Observe(duty, cards.GetValueOrDefault(duty.Card), _clock.UtcNow);

            if (outcome is null)
            {
                if (seen)
                {
                    book.SeenWorking(duty.Id);
                }

                continue;
            }

            (_, bool paused) = book.Outcome(duty.Id, outcome.Value, detail, failureLimit);
            Record(duty, $"run {duty.State.RunCount} {DutyPrompt.Word(outcome)}{(detail is null ? string.Empty : $": {detail}")}");

            if (paused)
            {
                Record(duty, $"paused by Theseus after {failureLimit} failed runs");
                Warn($"The duty \"{duty.Name}\" on {TitleOf(duty.Card)} paused itself after {failureLimit} failed runs: {detail}");
            }
        }
    }

    private void Act(DutyBook book, DutyDecision decision)
    {
        Duty duty = decision.Duty;

        switch (decision.Action)
        {
            case DutyAction.Run:
                Run(book, duty, decision.Missed);
                break;
            case DutyAction.Skip:
                book.Skipped(duty.Id, decision.Reason);
                Record(duty, $"skipped: {decision.Reason}");
                break;
            case DutyAction.Wait:
                if (!string.Equals(duty.State.Waiting, decision.Reason, StringComparison.Ordinal))
                {
                    book.Waiting(duty.Id, decision.Reason);
                    TheseusLog.Information("Duty {Id} \"{Name}\" on {Card}: waiting, {Why}", duty.Id, duty.Name, duty.Card, decision.Reason);
                }

                break;
            case DutyAction.End:
                book.End(duty.Id, decision.Reason);
                Record(duty, $"ended: {decision.Reason}");
                break;
        }
    }

    private void Run(DutyBook book, Duty duty, int missed)
    {
        DateTimeOffset since = duty.State.LastRunUtc ?? duty.SetUtc;
        IReadOnlyList<string> changes = [.. _stores.CardEvents.For(duty.Card)
            .Where(each => each.AtUtc > since && !each.Text.StartsWith("Duty ", StringComparison.Ordinal))
            .Select(each => $"{each.AtUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture)} {each.Text}")];
        string text = DutyPrompt.For(duty, changes, missed, TimeZoneInfo.Local);

        // Recorded before it is given, so a delivery that throws is a failed run, not one tried again at every look.
        book.Ran(duty.Id);
        DutyDelivery delivery = SafeDeliver(duty.Card, DutyRunReason.Duty, text);

        if (delivery.Kind == DutyDeliveryKind.Delivered)
        {
            Record(duty, $"run {duty.State.RunCount + 1} given: {delivery.Detail}{(missed > 0 ? $", catching up {missed} missed" : string.Empty)}");

            return;
        }

        (_, bool paused) = book.Outcome(duty.Id, DutyOutcome.NotDelivered, delivery.Detail, _settings.Read().Duties.FailureLimit);
        Record(duty, $"run {duty.State.RunCount + 1} not delivered: {delivery.Detail}");

        if (paused)
        {
            Warn($"The duty \"{duty.Name}\" on {TitleOf(duty.Card)} paused itself: {delivery.Detail}");
        }
    }

    private void ResumeFromQueue(DutyBook book, TheseusSettings board, IReadOnlyDictionary<string, DutyCard> cards, HashSet<string> given)
    {
        DutySettings settings = board.Duties;
        bool on = settings.QueueProjects.Count > 0;

        if (_queueOn != on)
        {
            _queueOn = on;
            TheseusLog.Information("Overnight queue: {State}", on ? $"on for {string.Join(", ", settings.QueueProjects)}" : "off for every project");
        }

        if (!on)
        {
            return;
        }

        // The pieces come from the last read of the projects; the cards' states are this look's, so a card paused, asking or
        // stopped since then is not woken, nor one a duty has just been given.
        IReadOnlyList<QueueCandidate> fresh = [.. _queueCandidates
            .Where(candidate => !given.Contains(candidate.Card.Key) && cards.ContainsKey(candidate.Card.Key))
            .Select(candidate => candidate with { Card = cards[candidate.Card.Key], StatusSinceUtc = cards[candidate.Card.Key].StatusSinceUtc })];

        DateOnly today = DateOnly.FromDateTime(_clock.UtcNow.LocalDateTime);

        foreach ((string? card, string? why) in _queueReasons.Changed([.. fresh.Select(candidate => (candidate.Card.Key,
                     OvernightQueue.Refusal(candidate, book.QueueRecordFor(candidate.Card.Key), settings, _clock.UtcNow, today)))]))
        {
            TheseusLog.Information("Overnight queue: {Card}: {Why}", card, why);
        }

        foreach (QueueResume resume in OvernightQueue.Choose(fresh, book.QueueRecordFor, settings, _clock.UtcNow, TimeZoneInfo.Local))
        {
            DutyDelivery delivery = SafeDeliver(resume.Card, DutyRunReason.Queue, resume.Instruction);
            string said = delivery.Kind == DutyDeliveryKind.Delivered
                ? $"Resumed by the overnight queue at {resume.Status}"
                : $"The overnight queue could not resume it: {delivery.Detail}";

            // Recorded either way, so a card it cannot reach is not tried again every half minute.
            book.QueueResumed(resume.Card, resume.Status);
            RecordDutyEvent(resume.Card, said);
        }
    }

    /// <summary>The queue's view of each current piece of a project, gathered as the projects are read.</summary>
    private void GatherQueueCandidates(string project, IReadOnlyList<PieceOfWork> pieces, TheseusSettings settings, List<QueueCandidate> into)
    {
        if (!settings.Duties.QueueIsOn(project))
        {
            return;
        }

        bool projectRunning = !settings.ProjectRunStates.ContainsKey(project);

        foreach (PieceOfWork? piece in pieces.Where(piece => piece.IsCurrentPiece && piece.Card is not null))
        {
            if (Board.Card(piece.CardKey) is not { } card)
            {
                continue;
            }

            PieceStatus status = piece.Status;

            into.Add(new QueueCandidate(DutyCardOf(card, settings), project)
            {
                ProjectRunning = projectRunning,
                HasUnfinishedPiece = status.State is StageNodeState.Busy or StageNodeState.ToDo or StageNodeState.DoneNoRecord,
                WaitsForOwner = status.WaitsForYou || status.State == StageNodeState.WaitingOnYou,
                IsVerifier = card.Workstream.Role == WorkstreamRole.Verifier,
                StatusSinceUtc = card.LifecycleSinceUtc,
                PieceTitle = string.IsNullOrWhiteSpace(piece.Workstream) ? piece.Name : piece.Workstream,
                Status = status.Text,
            });
        }
    }

    private DutyDelivery SafeDeliver(string card, DutyRunReason reason, string instruction)
    {
        try
        {
            return Deliver(card, reason, instruction);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            TheseusLog.Warning(exception, "Giving {Card} its {Reason} run failed", card, reason);

            return DutyDelivery.Failed(exception.Message);
        }
    }

    private DutyCard DutyCardOf(WorkstreamCardViewModel card, TheseusSettings settings)
    {
        Workstream workstream = card.Workstream;
        StopStep? step = card.IsLive ? StepsFor([card]).FirstOrDefault() : null;

        return new DutyCard(card.Key, card.Title, card.Lifecycle, card.IsLive || card.Lifecycle == SessionLifecycle.Ghost)
        {
            PausedByOwner = workstream is { IsPaused: true, PausedBy: null },
            PausedByCard = workstream is { IsPaused: true, PausedBy: { } by } ? TitleOf(by) : null,
            IsBlocked = workstream.IsBlocked,
            IsArchived = workstream.IsArchived,
            StoppedByOwner = settings.CardsStoppedByOwner.Contains(card.Key, StringComparer.OrdinalIgnoreCase)
                             || (workstream.Project is { } project && settings.ProjectRunStates.ContainsKey(project)),
            IsAsking = card.Question is not null,
            IsStopping = step is not null && _stores.StopRequests.Waiting(step.SessionId) is not null,
            StatusSinceUtc = card.LifecycleSinceUtc,
            TellWaiting = step is not null && Tells.Waiting.Waiting(step.SessionId) is not null,
        };
    }

    private bool CriterionTicked(Duty duty)
    {
        if (Board.Card(duty.Card)?.Workstream.Project is not { } project || duty.End.Criterion is not { } criterion)
        {
            return false;
        }

        return _projectReads.Current.FirstOrDefault(reading => string.Equals(reading.Name, project, StringComparison.OrdinalIgnoreCase))
            ?.File?.Objectives.SelectMany(objective => objective.Criteria)
            .Any(each => each.IsTicked && string.Equals(each.Text.Trim(), criterion.Trim(), StringComparison.OrdinalIgnoreCase)) == true;
    }

    /// <summary>Puts each card's duties on its face.</summary>
    private void ShowDuties()
    {
        if (_duties is not { } book)
        {
            return;
        }

        IReadOnlyList<Duty> live = book.Live;

        foreach (WorkstreamCardViewModel card in Board.Cards)
        {
            List<Duty> mine = live.Where(duty => string.Equals(duty.Card, card.Key, StringComparison.OrdinalIgnoreCase)).ToList();
            card.DutyText = string.Join(Environment.NewLine, DutyFace.Lines(mine, TimeZoneInfo.Local));
            card.DutyToolTip = DutyFace.ToolTip(mine, key => TitleOf(key));
            string key = card.Key;
            string title = card.Title;
            card.DutiesCommand ??= new Command(_ =>
                OpenDuties(title, duty => string.Equals(duty.Card, key, StringComparison.OrdinalIgnoreCase), key));
        }

        MirrorDutiesToProjects(live);

        foreach (ProjectCardViewModel project in Board.ProjectCards)
        {
            string name = project.Name;
            project.DutiesCommand ??= new Command(_ => OpenDuties(name, duty =>
                string.Equals(Board.Card(duty.Card)?.Workstream.Project, name, StringComparison.OrdinalIgnoreCase), null));
        }
    }

    /// <summary>
    /// Rewrites each project file's duty lines when they differ from its duties: under the objective whose table names each
    /// duty's card. A file that cannot be written now is left, and tried again at the next look.
    /// </summary>
    private void MirrorDutiesToProjects(IReadOnlyList<Duty> live)
    {
        foreach (ProjectFileReading? reading in _projectReads.Current.Where(reading => reading.IsReadable && reading.File is not null && reading.Text is not null))
        {
            Dictionary<string, IReadOnlyList<string>> byObjective = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

            foreach (ProjectObjective objective in reading.File!.Objectives)
            {
                HashSet<string> cards = objective.Workstreams.Select(row => row.Workstream).ToHashSet(StringComparer.OrdinalIgnoreCase);
                IReadOnlyList<string> lines = [.. live.Where(duty => cards.Contains(duty.Card))
                    .OrderBy(duty => TitleOf(duty.Card)).ThenBy(duty => duty.Name)
                    .Select(duty => ProjectDutyLines.Line(duty, TitleOf(duty.Card)))];

                if (lines.Count > 0)
                {
                    byObjective[objective.Number] = lines;
                }
            }

            string text = reading.Text!;

            if (byObjective.Count == 0 && !text.Contains(ProjectDutyLines.Prefix, StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(ProjectDutyLines.Write(text, byObjective), text, StringComparison.Ordinal))
            {
                continue;
            }

            try
            {
                WriteProjectFile(reading.Name, current => ProjectDutyLines.Write(current, byObjective));
                TheseusLog.Information("Wrote the duty lines of {Project}", reading.Name);
            }
            catch (ProjectEditRefusedException refused)
            {
                TheseusLog.Information("The duty lines of {Project} were not written now: {Why}", reading.Name, refused.Message);
            }
        }
    }

    private void Record(Duty duty, string what)
    {
        _stores.CardEvents.Append(new CardEvent(_clock.UtcNow, duty.Card, $"Duty \"{duty.Name}\" {what}") { Kind = CardEventKind.Duty });
        TheseusLog.Information("Duty {Id} \"{Name}\" on {Card}: {What}", duty.Id, duty.Name, duty.Card, what);
    }

    private string TitleOf(string key) => Board.Card(key)?.Title ?? key;

    /// <summary>
    /// Gives an open session Theseus's own instruction as its next turn, in its own words rather than as work handed in by a
    /// card: the tell waits for the hook, and the session is woken to take it.
    /// </summary>
    private string? HandInFromTheseus(WorkstreamCardViewModel card, string instruction)
    {
        if (!Theseus.Model.Stopping.HookInstallation.IsInstalled(SettingsFile()))
        {
            return "Theseus's stop hook is not installed, so it cannot hand work to an open session";
        }

        if (StepsFor([card]).FirstOrDefault() is not { } step)
        {
            return "it has no session to hand it to";
        }

        if (!Tells.Queue(card.Key, card.Title, step.SessionId, instruction, _clock.UtcNow))
        {
            return "its instruction could not be left for it";
        }

        return Wake(step, HandInMarker) == ConsoleTypingOutcome.Sent
            ? null
            : "its session could not be woken to take it";
    }
}
