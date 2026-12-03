using System.Windows.Threading;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using Theseus.Model.Running;

namespace Theseus.App.ViewModels;

/// <summary>
/// The independent check run without the owner's press: each
/// project's waiting builds get their verifier, or their scenario writer, as <see cref="CheckSteps"/> decides, and the
/// Waits line says what is under way. Clear up verifiers… stays a press: archiving is his.
/// </summary>
public sealed partial class ShellViewModel
{
    // Each step is tried once for a build's session, or a project's set of unnamed builds, so one that cannot be taken is not
    // tried on every refresh, while a build reworked in a new session is checked again.
    private readonly HashSet<string> _checksTried = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _checksQueued = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CheckPlan> _checkPlans = new(StringComparer.OrdinalIgnoreCase);

    // Each project's built work no scenario names yet, as last refreshed: what a writer started now is told to write for.
    private readonly Dictionary<string, IReadOnlyList<PieceOfWork>> _unnamedWork = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The run ledger, whose writer runs say how often Theseus has tried for the same work. Set by the app.</summary>
    public IRunLedger? RunLedger { get; set; }

    /// <summary>
    /// For a scenario writer, the built work of its project no scenario names yet, by slug: what its run is for, kept with
    /// the run so the retries follow its runs. Empty for any other card.
    /// </summary>
    public IReadOnlyList<string> UnnamedWorkFor(Workstream workstream)
    {
        ArgumentNullException.ThrowIfNull(workstream);

        return workstream.Role == WorkstreamRole.ScenarioWriter && WriterProject(workstream) is { } project
                                                                 && _unnamedWork.TryGetValue(project, out IReadOnlyList<PieceOfWork>? pieces)
            ? [.. pieces.Select(piece => piece.Name)]
            : [];
    }

    // Each project's writer's runs for each piece of its unnamed work, worked out once a refresh, so the start and the Waits
    // question count the same pieces the same way.
    private readonly Dictionary<string, IReadOnlyDictionary<string, int>> _writerTries = new(StringComparer.OrdinalIgnoreCase);

    // The ledger as read at most once every few seconds: the board refreshes often, and the file only grows as runs end.
    private (DateTimeOffset At, IReadOnlyList<RunRecord> Runs)? _ledgerRead;

    private IReadOnlyList<RunRecord> LedgerRuns()
    {
        if (RunLedger is null)
        {
            return [];
        }

        if (_ledgerRead is not { } read || _clock.UtcNow - read.At > TimeSpan.FromSeconds(5))
        {
            _ledgerRead = read = (_clock.UtcNow, RunLedger.Read());
        }

        return read.Runs;
    }

    private IReadOnlyDictionary<string, int> WriterTriesOf(string project) =>
        _writerTries.TryGetValue(project, out IReadOnlyDictionary<string, int>? tries) ? tries : new Dictionary<string, int>();

    // The built pieces waiting for a check that no scenario names, none with a check standing or reported.
    private List<PieceOfWork> UnnamedOf(IReadOnlyList<PieceOfWork> pieces) =>
    [
        .. pieces.Where(piece => piece is { IsCurrentPiece: true, Card: not null } && piece.Status.State == StageNodeState.HoldoutsNotRun
                                 && piece.PendingVerifiers.Count == 0 && !IsChecked(piece.CardKey)
                                 && Board.Card(piece.CardKey) is { } card && !_holdouts.IsNamed(card.Workstream)),
    ];

    /// <summary>
    /// Whether Theseus makes and starts the checks itself, and ends finished sessions. Set by the app alone: a view model
    /// built by a test or a tool that reads the window never starts or ends a session.
    /// </summary>
    public bool RunsChecksItself { get; set; }

    /// <summary>Shows a checklist confirmation, returning the keys ticked, or null when cancelled. Set by the app.</summary>
    public Func<ChecklistViewModel, IReadOnlyList<string>?>? AskChecklist { get; set; }

    /// <summary>Each project's steps as last worked out, by project, whether or not they were taken: read by tools.</summary>
    public IReadOnlyDictionary<string, CheckPlan> CheckPlans => _checkPlans;

    /// <summary>The steps for a project's pieces, from the holdout folders and the board as last refreshed.</summary>
    private CheckPlan CheckPlanOf(ProjectFileReading reading, IReadOnlyList<PieceOfWork> pieces)
    {
        List<WorkstreamCardViewModel> writers = WritersOf(reading.Name);
        HoldoutLocation location = _holdouts.LocationOfProject(reading.Name);
        CheckPlan plan = CheckSteps.For(pieces, piece => Board.Card(piece.CardKey) is { } card && _holdouts.IsNamed(card.Workstream),
            writerStands: writers.Count > 0,
            writerRunning: writers.Any(card => card.IsLive || _launcher.InFlight.IsInFlight(card.Key)),
            canWrite: !string.IsNullOrWhiteSpace(location.Folder) && !location.IsMissing,
            idleWriter: writers.FirstOrDefault(card => !card.IsLive && !_launcher.InFlight.IsInFlight(card.Key) && !IsHeld(card))?.Key,
            isChecked: piece => IsChecked(piece.CardKey),
            isHeld: piece => Board.Card(piece.CardKey) is not { } card || IsHeld(card));
        _checkPlans[reading.Name] = plan;
        List<PieceOfWork> unnamed = UnnamedOf(pieces);
        _unnamedWork[reading.Name] = unnamed;
        _writerTries[reading.Name] = writers.FirstOrDefault() is { } writer && unnamed.Count > 0
            ? WriterRetry.Fruitless(LedgerRuns(), writer.Key, [.. unnamed.Select(piece => piece.Name)])
            : new Dictionary<string, int>();

        return plan;
    }

    private List<WorkstreamCardViewModel> WritersOf(string project) =>
    [
        .. Board.Cards.Where(card => card.Workstream is { Role: WorkstreamRole.ScenarioWriter, IsArchived: false }
                                     && string.Equals(WriterProject(card.Workstream), project, StringComparison.OrdinalIgnoreCase)),
    ];

    // A build whose verifier reported has had its check: it waits for its own records, and is not checked again however
    // often Theseus restarts (review of the follow-on, M1). A rejected report does not count.
    private bool IsChecked(string build) =>
        (Chains?.AllLinks ?? []).Any(link => link.IsActive && link.Kind == LinkKind.ReportsBack
                                             && string.Equals(link.To, build, StringComparison.OrdinalIgnoreCase)
                                             && link.LatestReport is not null && !link.ReportIsRejected
                                             && Board.Card(link.From)?.Workstream.Role == WorkstreamRole.Verifier);

    // What the owner held is not started by Theseus: paused, blocked, archived or stopped by him (review of the follow-on, M3).
    private bool IsHeld(WorkstreamCardViewModel card) =>
        card.Workstream is { IsArchived: true } or { IsBlocked: true } or { IsPaused: true }
        || card.Workstream.PausedBy is not null
        || _settings.Read().CardsStoppedByOwner.Contains(card.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a verifier cannot run under today's rules: its brief predates Checks lines, or no scenario names its build.
    /// It neither stands nor asks for a start; Clear up verifiers… takes it.
    /// </summary>
    // A running one is never obsolete: it still stands, so no second verifier is made beside it (review of the follow-ups, S1).
    private bool IsObsolete(WorkstreamCardViewModel card) =>
        card.Workstream.Role == WorkstreamRole.Verifier && !card.IsLive
        && (!card.Workstream.Prompt.Contains(VerifierBrief.ChecksMarker, StringComparison.Ordinal)
            || (SubjectOf(card.Key) is { } subject && Board.Card(subject) is { } build && _holdouts.Names(build.Workstream) == false));

    // The card a verifier checks: its latest active report-back link's other end.
    private string? SubjectOf(string verifier) =>
        (Chains?.AllLinks ?? []).Where(link => link.IsActive && link.Kind == LinkKind.ReportsBack
                                                 && string.Equals(link.From, verifier, StringComparison.OrdinalIgnoreCase))
            .OrderBy(link => link.CreatedUtc).LastOrDefault()?.To;

    private bool ProjectIsStopped(string project) => _settings.Read().ProjectRunStates.ContainsKey(project);

    /// <summary>Queues a project's steps for after the board has been drawn, never while it is being built.</summary>
    private void TakeCheckSteps(ProjectFileReading reading, IReadOnlyList<PieceOfWork> pieces, CheckPlan plan)
    {
        if (!RunsChecksItself || !_launcher.CanLaunch || ProjectIsStopped(reading.Name) || _checksQueued.Contains(reading.Name))
        {
            return;
        }

        List<string> verify = plan.VerifyKeys.Where(key => Board.Card(key) is { } card && !_checksTried.Contains(Tried(card))).ToList();
        List<PieceOfWork> unnamedPieces = UnnamedOf(pieces);
        List<string> unnamed = unnamedPieces.Select(piece => piece.CardKey).ToList();
        IReadOnlyDictionary<string, int> tries = WriterTriesOf(reading.Name);
        string writerTry = WriterTry(reading.Name, unnamedPieces, tries);
        bool mayTry = MayTryWriter(reading.Name, unnamedPieces);
        string? writeBeside = plan.MakeWriter && mayTry ? unnamed.FirstOrDefault() : null;
        string? startWriter = plan.StartWriter is { } idle && mayTry ? idle : null;

        if (verify.Count == 0 && writeBeside is null && startWriter is null)
        {
            return;
        }

        _checksQueued.Add(reading.Name);
        _dispatcher.PostWhenIdle(() =>
        {
            _checksQueued.Remove(reading.Name);

            // Looked at again: the owner may have stopped or paused something while this waited (review of the follow-on, M5).
            if (!RunsChecksItself || !_launcher.CanLaunch || ProjectIsStopped(reading.Name))
            {
                return;
            }

            if ((startWriter ?? writeBeside) is not null)
            {
                _checksTried.Add(writerTry);
            }

            if (startWriter is not null && Board.Card(startWriter) is { IsLive: false } writer && !IsHeld(writer)
                && !_launcher.InFlight.IsInFlight(writer.Key))
            {
                TheseusLog.Information("Starting the scenario writer {Writer} for {Project} itself, for {Work}: it stood and was not running; its runs for each so far: {Tries}",
                    startWriter, reading.Name, string.Join(", ", unnamedPieces.Select(piece => piece.Name)), WriterRetry.Key(tries));
                StartMany([writer.Workstream], explain: false);
            }

            if (writeBeside is not null && WritersOf(reading.Name).Count == 0 && Board.Card(writeBeside) is { } build)
            {
                TheseusLog.Information("Making the scenario writer for {Project} itself: no scenario names {Builds}", reading.Name, string.Join(", ", unnamed));
                WriteScenarios(build, quietly: true);
            }

            List<WorkstreamCardViewModel> now = verify.Select(Board.Card).OfType<WorkstreamCardViewModel>()
                .Where(card => !card.IsLive && !IsHeld(card) && !IsChecked(card.Key) && WhyCannotVerify(card) is null).ToList();

            _checksTried.UnionWith(now.Select(Tried));

            if (now.Count > 0)
            {
                TheseusLog.Information("Making and starting verifiers itself for {Project}: {Builds}", reading.Name, string.Join(", ", now.Select(card => card.Key)));
                VerifyManyWithHoldouts([.. now.Select(card => card.Key)], quietly: true);
            }
        });
    }

    private const string WriterTryPrefix = "writer:";

    // Keyed on the writer's runs for each piece, so each run that ends lets the next be tried, with no restart; with no runs
    // counted (no ledger, or a writer run in a tab) it is the pieces alone, tried once while Theseus runs, as before.
    private static string WriterTry(string project, IReadOnlyList<PieceOfWork> unnamed, IReadOnlyDictionary<string, int> tries) =>
        $"{WriterTryPrefix}{project}:{(tries.Count > 0 ? WriterRetry.Key(tries) : string.Join(",", unnamed.Select(piece => piece.Name).Order(StringComparer.OrdinalIgnoreCase)))}";

    // Whether Theseus may start the project's writer by itself now: some piece has tries left, and this count is untried.
    private bool MayTryWriter(string project, IReadOnlyList<PieceOfWork> unnamed)
    {
        IReadOnlyDictionary<string, int> tries = WriterTriesOf(project);

        return (tries.Count == 0 || WriterRetry.MayStart(tries)) && !_checksTried.Contains(WriterTry(project, unnamed, tries));
    }

    // A scenario writer whose breaker the owner reset is started again by Theseus, as the Waits line said it would be.
    private void ForgetWriterTries() => _checksTried.RemoveWhere(tried => tried.StartsWith(WriterTryPrefix, StringComparison.Ordinal));

    /// <summary>
    /// The waiting builds whose check Theseus will not start, one line for each reason: the project stopped, its scenario
    /// writer paused or stopped by its breaker, no holdout folder, no scenario naming them once the writer has had its go,
    /// and the like. Without them a build stuck there said nothing at all (review of P1, blocker 1). A build still being
    /// worked on, held by the owner, or about to be helped by a scenario writer Theseus is making or starting, is left out.
    /// </summary>
    private List<WaitItem> ChecksThatCannotRun(ProjectFileReading reading, IReadOnlyList<PieceOfWork> pieces, CheckPlan plan)
    {
        List<PieceOfWork> waiting = pieces
            .Where(piece => piece is { IsCurrentPiece: true, Card: not null, CheckReported: null }
                            && piece.Status.State == StageNodeState.HoldoutsNotRun && piece.PendingVerifiers.Count == 0
                            && !IsChecked(piece.CardKey)
                            && Board.Card(piece.CardKey) is { IsLive: false } card && !IsHeld(card))
            .ToList();
        List<WorkstreamCardViewModel> writers = WritersOf(reading.Name);
        bool busy = writers.Any(card => card.IsLive || _launcher.InFlight.IsInFlight(card.Key));
        WorkstreamCardViewModel? heldWriter = !busy && writers.Count > 0 && writers.All(IsHeld)
            ? writers.FirstOrDefault(card => card.Workstream.Breaker is not null) ?? writers[0]
            : null;
        WaitItem? hold = CheckHold.For(reading.Name, ProjectIsStopped(reading.Name), waiting,
            piece => Board.Card(piece.CardKey) is { } card && _holdouts.IsNamed(card.Workstream), heldWriter?.Workstream, heldWriter is not null);
        List<WaitItem> held = hold is null ? [] : [hold];

        // A writer that has had its tries for every piece is asked about, once, rather than started again: counted over the same
        // pieces as its start, so the two never disagree and leave a build with nothing said.
        IReadOnlyDictionary<string, int> tries = WriterTriesOf(reading.Name);
        IReadOnlyList<string> spent = WriterRetry.Spent(tries);

        if (!busy && hold is null && tries.Count > 0 && !WriterRetry.MayStart(tries) && writers.FirstOrDefault(card => !IsHeld(card)) is { } writer
            && waiting.Where(piece => spent.Contains(piece.Name, StringComparer.OrdinalIgnoreCase)).ToList() is { Count: > 0 } wroteNothing)
        {
            held.Add(WriterRetry.Question(reading.File?.Title ?? reading.Name, writer.Workstream, wroteNothing,
                wroteNothing.Min(piece => tries[piece.Name])));
            waiting = [.. waiting.Where(piece => !wroteNothing.Contains(piece))];
        }

        List<(PieceOfWork Piece, WorkstreamCardViewModel Card, string? Why)> stuck = waiting
            .Where(piece => hold?.Pieces.Contains(piece.Name) != true)
            .Select(piece => (Piece: piece, Card: Board.Card(piece.CardKey)!))
            .Select(pair => (pair.Piece, pair.Card, Why: WhyCannotVerify(pair.Card)))
            .Where(each => each.Why is not null)
            .ToList();

        if (stuck.Count == 0 || busy)
        {
            return held;
        }

        if ((plan.MakeWriter || plan.StartWriter is not null) && MayTryWriter(reading.Name, UnnamedOf(pieces)))
        {
            return held;
        }

        return
        [
            .. held,
            .. stuck.GroupBy(each => each.Why!, StringComparer.Ordinal).Select(group => new WaitItem(WaitKind.CheckCannotRun,
                Sentence(group.Key), [.. group.Select(each => each.Piece.Name)])
            {
                CardKey = group.First().Card.Key,
                Subject = group.Count() == 1
                    ? group.First().Piece.Title
                    : $"{group.Count()} builds ({string.Join(", ", group.Select(each => each.Piece.Title))})",
            }),
        ];
    }


    /// <summary>"Let it run again" on a card the owner paused that Theseus made: unpaused and started (review of 1.6b, finding 3).</summary>
    public void UnpauseAndStart(string cardKey)
    {
        if (Board.Card(cardKey) is not { } card)
        {
            return;
        }

        PauseAll([card], pause: false);

        if (Board.Card(cardKey) is { IsLive: false } unpaused)
        {
            StartMany([unpaused.Workstream], trigger: "LetItRunAgain");
        }
    }

    /// <summary>"Leave it paused" on a paused card's question: recorded, and the question is not asked again for this pause (1.6b).</summary>
    public void LeavePaused(string cardKey, DateTimeOffset pausedUtc)
    {
        _stores.LeftPaused.Leave(cardKey, pausedUtc);
        _stores.OwnerEvents.Add(new OwnerEvent(cardKey, "The owner chose to leave you paused.", _clock.UtcNow));
        Notice = $"{Board.Card(cardKey)?.Title ?? cardKey} stays paused.";
        Refresh();
    }

    // A writer's tripped breaker said with the builds it holds up is not said a second time on its own.
    private List<WaitItem> WaitsOnTheChecks(ProjectFileReading reading, IReadOnlyList<PieceOfWork> pieces, CheckPlan plan,
        IEnumerable<WorkstreamCardViewModel> cards)
    {
        List<WaitItem> cannotRun = ChecksThatCannotRun(reading, pieces, plan);
        IEnumerable<WaitItem> headless = HeadlessWaits.ForProject(reading.Name, cards.Select(card => card.Workstream), _projectReads.Current,
                key => Headless?.StateOf(key))
            .Where(wait => !cannotRun.Any(each => each.Kind == wait.Kind && string.Equals(each.CardKey, wait.CardKey, StringComparison.OrdinalIgnoreCase)));

        // A pause the owner chose to leave is not asked about again until the card is paused again (1.6b).
        return [.. cannotRun.Concat(headless).Where(wait => !(wait is { Kind: WaitKind.ResetBreaker or WaitKind.CheckCannotRun, CardKey: { } key, Since: { } since }
                                                               && _stores.LeftPaused.IsLeft(key, since)))];
    }

    private static string Sentence(string text) => text.EndsWith('.') ? text : text + ".";

    /// <summary>
    /// Check it now: takes the next step of the independent check
    /// of a card's current piece, whatever it is, and says what it did, or the one reason it cannot. A writer the owner
    /// paused is asked about, never started over him.
    /// </summary>
    private void CheckItNow(string key)
    {
        if (Board.Card(key) is not { } card)
        {
            return;
        }

        RefreshStandingVerifiers();
        string? project = card.Workstream.Project;
        string title = project is null ? "this card" : Readable(project)?.File?.Title ?? project;
        List<WorkstreamCardViewModel> writers = project is null ? [] : WritersOf(project);
        HoldoutLocation location = project is null ? _holdouts.LocationOf(card.Workstream) : _holdouts.LocationOfProject(project);
        PieceCard? idleVerifier = _standingVerifiers.GetValueOrDefault(card.Key, []).FirstOrDefault(VerifierCards.NeedsAStart);
        IEnumerable<WorkstreamCardViewModel> verifiers = Board.Cards.Where(each => each.Workstream.Role == WorkstreamRole.Verifier && SubjectOf(each.Key) is { } subject
                                                  && string.Equals(subject, card.Key, StringComparison.OrdinalIgnoreCase));
        CheckNowFacts facts = new CheckNowFacts
        {
            ProjectStopped = project is not null && ProjectIsStopped(project),
            CheckRunning = verifiers.Any(each => each.IsLive || _launcher.InFlight.IsInFlight(each.Key)),
            IsNamed = idleVerifier is not null || _holdouts.IsNamed(card.Workstream),
            WhyNot = idleVerifier is not null ? null : WhyCannotVerify(card),
            WhyNoWriter = string.IsNullOrWhiteSpace(location.Folder) || location.IsMissing
                ? _holdouts.WhyCannotVerify(card.Workstream, card.Title) ?? "it has no folder to write in"
                : null,
            WriterStands = writers.Count > 0,
            WriterRunning = writers.Any(each => each.IsLive || _launcher.InFlight.IsInFlight(each.Key)),
            WriterHeld = writers.Count > 0 && writers.All(IsHeld),
        };
        WorkstreamCardViewModel? held = writers.Count > 0 && writers.All(IsHeld) ? writers.FirstOrDefault(each => each.Workstream.Breaker is not null) ?? writers[0] : null;
        CheckNowStep step = CheckNowStep.For(card.Title, title, facts with { WriterHold = held is null ? null : HoldOf(held) });
        TheseusLog.Information("Check it now on {Workstream}: {Kind}, {Sentence}", card.Key, step.Kind, step.Sentence);
        string before = Notice;

        switch (step.Kind)
        {
            case CheckNowKind.StartCheck when idleVerifier is not null && Board.Card(idleVerifier.Key) is { } verifier:
                StartVerifier(verifier);
                Said(Started(verifier.Key), step.Sentence, before);
                break;
            case CheckNowKind.StartCheck:
                VerifyWithHoldouts(card);
                RefreshStandingVerifiers();
                Said(_standingVerifiers.GetValueOrDefault(card.Key, []).Any(each => Started(each.Key)), step.Sentence, before);
                break;
            case CheckNowKind.MakeWriter:
                WriteScenarios(card, quietly: true);
                Said(project is not null && WritersOf(project).Any(each => Started(each.Key)), step.Sentence, before);
                break;
            case CheckNowKind.StartWriter when writers.FirstOrDefault(each => !IsHeld(each)) is { } writer:
                StartMany([writer.Workstream], trigger: nameof(CheckItNow));
                Said(Started(writer.Key), step.Sentence, before);
                break;
            case CheckNowKind.AskToStartWriter when held is not null:
                // A paused or blocked card's start asks about its mark itself; a breaker or the owner's stop is asked about here.
                if (held.Workstream.Breaker is null && !_settings.Read().CardsStoppedByOwner.Contains(held.Key, StringComparer.OrdinalIgnoreCase)
                    || ConfirmProjectCard?.Invoke(step.Sentence, "Start it") == true)
                {
                    RunWriterAgain(held.Key);
                    Said(Started(held.Key), $"Started {held.Title}. The check of {card.Title} starts by itself once a test case names it.", before);
                }

                break;
            case CheckNowKind.Underway:
                Notice = step.Sentence;
                break;
            default:
                Refuse($"Can't check {card.Title} yet", step.Sentence);
                break;
        }
    }

    // What a held writer's sentence says of it, from its actual mark.
    private string HoldOf(WorkstreamCardViewModel writer) =>
        writer.Workstream.Breaker is not null ? "stopped itself after runs that made no progress"
        : writer.Workstream.IsBlocked ? "is marked blocked"
        : writer.Workstream.IsPaused || writer.Workstream.PausedBy is not null ? "is paused"
        : _settings.Read().CardsStoppedByOwner.Contains(writer.Key, StringComparer.OrdinalIgnoreCase) ? "was stopped by you"
        : "is archived";

    // Whether a card's session is now starting, queued or running.
    private bool Started(string key) =>
        Board.Card(key) is { IsLive: true } || _launcher.InFlight.IsInFlight(key) || Headless?.Holds(key) == true;

    // Says what Check it now did only when it did it: a refused start has said why already, and is left to stand.
    private void Said(bool started, string sentence, string? before)
    {
        if (started)
        {
            Notice = sentence;
        }
        else if (string.Equals(Notice, before, StringComparison.Ordinal))
        {
            Notice = "Check it now started nothing: the start was refused or cancelled.";
        }
    }

    /// <summary>
    /// Run it again, from the writer's question in Waits for you, or from Check it now once the owner said yes: starts the
    /// project's scenario writer in a fresh session, its breaker reset first if it tripped.
    /// </summary>
    private void RunWriterAgain(string key)
    {
        if (Board.Card(key) is not { IsLive: false } writer)
        {
            return;
        }

        if (writer.Workstream.Breaker is not null)
        {
            ResetBreakerAndStart(key);

            return;
        }

        StartMany([writer.Workstream], trigger: nameof(RunWriterAgain));
    }

    // A build's check is tried once for the session that built it: reworked in a new session, it is checked again.
    private static string Tried(WorkstreamCardViewModel build) => $"verify:{build.Key}:{build.Workstream.LastSessionId}";
}
