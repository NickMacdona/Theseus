using System.Windows.Threading;
using Theseus.Core.Diagnostics;
using Theseus.Core.Domain;
using Theseus.Core.Links;
using Theseus.Core.Projects;
using Theseus.Core.Running;

namespace Theseus.App.ViewModels;

/// <summary>
/// The independent check run without the owner's press (git-22, 2026-11-23: nothing Theseus makes waits on him): each
/// project's waiting builds get their verifier, or their scenario writer, as <see cref="CheckSteps"/> decides, and the
/// Waits line says what is under way. Clear up verifiers… stays a press: archiving is his.
/// </summary>
public sealed partial class ShellViewModel
{
    // The dispatcher the view model was made on, the window's: the steps are queued there, after the board is drawn.
    private readonly Dispatcher _checksDispatcher = Dispatcher.CurrentDispatcher;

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
    /// the run so the retries follow its runs (checks-run-by-themselves, 2026-11-28). Empty for any other card.
    /// </summary>
    public IReadOnlyList<string> UnnamedWorkFor(Workstream workstream)
    {
        ArgumentNullException.ThrowIfNull(workstream);

        return workstream.Role == WorkstreamRole.ScenarioWriter && WriterProject(workstream) is { } project
                                                                 && _unnamedWork.TryGetValue(project, out var pieces)
            ? [.. pieces.Select(piece => piece.Name)]
            : [];
    }

    // The writer's ended runs for this work, which still no scenario names.
    private int FruitlessRuns(string writer, IReadOnlyList<PieceOfWork> unnamed) =>
        RunLedger is null || unnamed.Count == 0 ? 0 : WriterRetry.Fruitless(RunLedger.Read(), writer, [.. unnamed.Select(piece => piece.Name)]);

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
        var writers = WritersOf(reading.Name);
        var location = _holdouts.LocationOfProject(reading.Name);
        var plan = CheckSteps.For(pieces, piece => Board.Card(piece.CardKey) is { } card && _holdouts.IsNamed(card.Workstream),
            writerStands: writers.Count > 0,
            writerRunning: writers.Any(card => card.IsLive || _launcher.InFlight.IsInFlight(card.Key)),
            canWrite: !string.IsNullOrWhiteSpace(location.Folder) && !location.IsMissing,
            idleWriter: writers.FirstOrDefault(card => !card.IsLive && !_launcher.InFlight.IsInFlight(card.Key) && !IsHeld(card))?.Key,
            isChecked: piece => IsChecked(piece.CardKey),
            isHeld: piece => Board.Card(piece.CardKey) is not { } card || IsHeld(card));
        _checkPlans[reading.Name] = plan;
        _unnamedWork[reading.Name] = UnnamedOf(pieces);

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
    /// It neither stands nor asks for a start; Clear up verifiers… takes it (git-22, 2026-11-23).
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

        var verify = plan.VerifyKeys.Where(key => Board.Card(key) is { } card && !_checksTried.Contains(Tried(card))).ToList();
        var unnamedPieces = UnnamedOf(pieces);
        var unnamed = unnamedPieces.Select(piece => piece.CardKey).ToList();
        var fruitless = plan.StartWriter is { } standing ? FruitlessRuns(standing, unnamedPieces) : 0;
        var writerTry = WriterTry(reading.Name, unnamed, fruitless);
        var mayTry = WriterRetry.MayStart(fruitless) && !_checksTried.Contains(writerTry);
        var writeBeside = plan.MakeWriter && mayTry ? unnamed.FirstOrDefault() : null;
        var startWriter = plan.StartWriter is { } idle && mayTry ? idle : null;

        if (verify.Count == 0 && writeBeside is null && startWriter is null)
        {
            return;
        }

        _checksQueued.Add(reading.Name);
        _checksDispatcher.BeginInvoke(DispatcherPriority.Background, () =>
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
                TheseusLog.Information("Starting the scenario writer {Writer} for {Project} itself, for {Work}: it stood and was not running, after {Fruitless} of its runs for that work",
                    startWriter, reading.Name, string.Join(", ", unnamedPieces.Select(piece => piece.Name)), fruitless);
                StartMany([writer.Workstream], explain: false);
            }

            if (writeBeside is not null && WritersOf(reading.Name).Count == 0 && Board.Card(writeBeside) is { } build)
            {
                TheseusLog.Information("Making the scenario writer for {Project} itself: no scenario names {Builds}", reading.Name, string.Join(", ", unnamed));
                WriteScenarios(build, quietly: true);
            }

            var now = verify.Select(Board.Card).OfType<WorkstreamCardViewModel>()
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

    // Keyed on the writer's runs for the work as well, so each run that ends lets the next be tried, with no restart.
    private static string WriterTry(string project, IEnumerable<string> unnamed, int fruitless) =>
        $"{WriterTryPrefix}{project}:{string.Join(",", unnamed.Order(StringComparer.OrdinalIgnoreCase))}:{fruitless}";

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
        var waiting = pieces
            .Where(piece => piece is { IsCurrentPiece: true, Card: not null, CheckReported: null }
                            && piece.Status.State == StageNodeState.HoldoutsNotRun && piece.PendingVerifiers.Count == 0
                            && !IsChecked(piece.CardKey)
                            && Board.Card(piece.CardKey) is { IsLive: false } card && !IsHeld(card))
            .ToList();
        var writers = WritersOf(reading.Name);
        var busy = writers.Any(card => card.IsLive || _launcher.InFlight.IsInFlight(card.Key));
        var heldWriter = !busy && writers.Count > 0 && writers.All(IsHeld)
            ? writers.FirstOrDefault(card => card.Workstream.Breaker is not null) ?? writers[0]
            : null;
        var hold = CheckHold.For(reading.Name, ProjectIsStopped(reading.Name), waiting,
            piece => Board.Card(piece.CardKey) is { } card && _holdouts.IsNamed(card.Workstream), heldWriter?.Workstream, heldWriter is not null);
        List<WaitItem> held = hold is null ? [] : [hold];

        // A writer that has had its tries for this work is asked about, once, rather than started again.
        var unnamedWaiting = waiting.Where(piece => !_holdouts.IsNamed(Board.Card(piece.CardKey)!.Workstream)).ToList();

        if (!busy && hold is null && unnamedWaiting.Count > 0 && writers.FirstOrDefault(card => !IsHeld(card)) is { } writer
            && FruitlessRuns(writer.Key, unnamedWaiting) is var fruitless && !WriterRetry.MayStart(fruitless))
        {
            held.Add(WriterRetry.Question(reading.File?.Title ?? reading.Name, writer.Workstream, unnamedWaiting, fruitless));
            waiting = [.. waiting.Where(piece => !unnamedWaiting.Contains(piece))];
        }

        var stuck = waiting
            .Where(piece => hold?.Pieces.Contains(piece.Name) != true)
            .Select(piece => (Piece: piece, Card: Board.Card(piece.CardKey)!))
            .Select(pair => (pair.Piece, pair.Card, Why: WhyCannotVerify(pair.Card)))
            .Where(each => each.Why is not null)
            .ToList();

        if (stuck.Count == 0 || busy)
        {
            return held;
        }

        var unnamedStuck = stuck.Where(each => !_holdouts.IsNamed(each.Card.Workstream)).ToList();
        var unnamed = unnamedStuck.Select(each => each.Card.Key).ToList();
        var tries = plan.StartWriter is { } standing ? FruitlessRuns(standing, [.. unnamedStuck.Select(each => each.Piece)]) : 0;

        if ((plan.MakeWriter || plan.StartWriter is not null) && WriterRetry.MayStart(tries) && !_checksTried.Contains(WriterTry(reading.Name, unnamed, tries)))
        {
            return held;
        }

        return
        [
            .. held,
            .. stuck.GroupBy(each => each.Why!, StringComparer.Ordinal).Select(group => new WaitItem(WaitKind.CheckCannotRun,
                group.Count() == 1
                    ? $"{group.First().Piece.Title}: its independent check cannot run. {Sentence(group.Key)}"
                    : $"{group.Count()} builds cannot have their independent check, {string.Join(", ", group.Select(each => each.Piece.Title))}. {Sentence(group.Key)}",
                [.. group.Select(each => each.Piece.Name)])
            {
                CardKey = group.First().Card.Key,
            }),
        ];
    }

    // A writer's tripped breaker said with the builds it holds up is not said a second time on its own.
    private List<WaitItem> WaitsOnTheChecks(ProjectFileReading reading, IReadOnlyList<PieceOfWork> pieces, CheckPlan plan,
        IEnumerable<WorkstreamCardViewModel> cards)
    {
        var cannotRun = ChecksThatCannotRun(reading, pieces, plan);
        var headless = HeadlessWaits.ForProject(reading.Name, cards.Select(card => card.Workstream), _projectReads.Current,
                key => Headless?.StateOf(key))
            .Where(wait => !cannotRun.Any(each => each.Kind == wait.Kind && string.Equals(each.CardKey, wait.CardKey, StringComparison.OrdinalIgnoreCase)));

        return [.. cannotRun, .. headless];
    }

    private static string Sentence(string text) => text.EndsWith('.') ? text : text + ".";

    /// <summary>
    /// Check it now (Nigel, 2026-11-28: "how do I force the check to happen"): takes the next step of the independent check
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
        var project = card.Workstream.Project;
        var title = project is null ? "this card" : Readable(project)?.File?.Title ?? project;
        var writers = project is null ? [] : WritersOf(project);
        var location = project is null ? _holdouts.LocationOf(card.Workstream) : _holdouts.LocationOfProject(project);
        var idleVerifier = _standingVerifiers.GetValueOrDefault(card.Key, []).FirstOrDefault(VerifierCards.NeedsAStart);
        var verifiers = Board.Cards.Where(each => each.Workstream.Role == WorkstreamRole.Verifier && SubjectOf(each.Key) is { } subject
                                                  && string.Equals(subject, card.Key, StringComparison.OrdinalIgnoreCase));
        var facts = new CheckNowFacts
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
        var step = CheckNowStep.For(card.Title, title, facts);
        TheseusLog.Information("Check it now on {Workstream}: {Kind}, {Sentence}", card.Key, step.Kind, step.Sentence);

        switch (step.Kind)
        {
            case CheckNowKind.StartCheck when idleVerifier is not null && Board.Card(idleVerifier.Key) is { } verifier:
                StartVerifier(verifier);
                Notice = step.Sentence;
                break;
            case CheckNowKind.StartCheck:
                VerifyWithHoldouts(card);
                Notice = step.Sentence;
                break;
            case CheckNowKind.MakeWriter:
                WriteScenarios(card, quietly: true);
                Notice = step.Sentence;
                break;
            case CheckNowKind.StartWriter when writers.FirstOrDefault(each => !IsHeld(each)) is { } writer:
                StartMany([writer.Workstream], trigger: nameof(CheckItNow));
                Notice = step.Sentence;
                break;
            case CheckNowKind.AskToStartWriter when writers.FirstOrDefault() is { } held:
                if (ConfirmProjectCard?.Invoke(step.Sentence, "Start it") == true)
                {
                    RunWriterAgain(held.Key);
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
