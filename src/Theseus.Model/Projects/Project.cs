namespace Theseus.Model.Projects;

/// <summary>
/// One readable project, as its file and the board say: who belongs to it, which of its pieces are open, which owner's
/// gates have passed and which of its cards another project names too.
/// </summary>
public sealed class Project
{
    private readonly ProjectBoardFacts _board;
    private readonly HashSet<string> _working;

    /// <summary>Reads a project from its file and the board.</summary>
    /// <param name="reading">The project as read; it must read.</param>
    /// <param name="board">What the board knows.</param>
    /// <param name="places">Where every card is, across every project.</param>
    public Project(ProjectFileReading reading, ProjectBoardFacts board, CardPlaces places)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(places);

        if (!reading.IsReadable)
        {
            throw new ArgumentException($"{reading.Name} does not read, so it is not a project to ask.", nameof(reading));
        }

        Reading = reading;
        _board = board;
        Pieces = PiecesOfWork.WithReports(
            PiecesOfWork.Build(reading, LatestAcceptanceOf, board.Cards, board.Links, places.Members, board.Reports),
            reading, board.Reported);
        WorkedPieces = [.. Pieces.Where(piece => piece.IsCurrentPiece && piece.Card is not null)];
        _working = WorkedPieces.Select(piece => piece.CardKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Members = board.Cards.Where(card => places.ProjectOf(card) is { } project && IsNamed(project))
            .Select(card => card.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Others = [.. board.Cards.Where(card => Members.Contains(card.Key) && !_working.Contains(card.Key))];
        Clashes = [.. places.Members.CardClashes.Where(clash => clash.Concerns(Name))];
    }

    /// <summary>A project as its text alone says, for a change: a change needs nothing from the board.</summary>
    /// <param name="name">Its folder's name.</param>
    /// <param name="text">Its file's text.</param>
    /// <exception cref="ProjectEditRefusedException">The text does not read.</exception>
    public Project(string name, string text)
        : this(Readable(ProjectFileReader.Read(name, text) with { Text = text }), ProjectBoardFacts.Empty)
    {
    }

    private Project(ProjectFileReading reading, ProjectBoardFacts board)
        : this(reading, board, new CardPlaces(ProjectMembers.From([reading]), []))
    {
    }

    /// <summary>The project as read.</summary>
    public ProjectFileReading Reading { get; }

    /// <summary>Its name: its folder's.</summary>
    public string Name => Reading.Name;

    /// <summary>Its file.</summary>
    public ProjectFile File => Reading.File!;

    /// <summary>Its pieces of work, in file order, then the linked cards no file lists.</summary>
    public IReadOnlyList<PieceOfWork> Pieces { get; }

    /// <summary>The cards on the board that belong to it, by key: those its table names, and their verifiers.</summary>
    public IReadOnlySet<string> Members { get; }

    /// <summary>Its cards that work no current piece of it, such as its verifiers.</summary>
    public IReadOnlyList<PieceCard> Others { get; }

    /// <summary>The cards it names that another project names too.</summary>
    public IReadOnlyList<ProjectClash> Clashes { get; }

    /// <summary>Its pieces whose work is not finished: neither done nor needing nothing more.</summary>
    public IReadOnlyList<PieceOfWork> OpenPieces => [.. Pieces.Where(piece => !piece.IsObjectiveDone && piece.Status.State is not
        (StageNodeState.Done or StageNodeState.DoneNoRecord or StageNodeState.NotNeeded or StageNodeState.HandedOn))];

    /// <summary>The pieces whose card is at work on them now.</summary>
    public IReadOnlyList<PieceOfWork> WorkedPieces { get; }

    /// <summary>How many of its specs the owner has accepted, at any version.</summary>
    public int AcceptedSpecs => _board.Acceptances.Count(acceptance => IsNamed(acceptance.Project));

    /// <summary>The pieces whose owner's gate has passed at the spec on disk now, by name.</summary>
    public IReadOnlyList<string> PassedGates => [.. Pieces.Where(piece => GateOf(piece.Name).IsPassed).Select(piece => piece.Name)];

    /// <summary>What the top of its view says, and everything that waits for the owner.</summary>
    public ProjectOverview Overview(ProjectOverviewFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        return ProjectOverview.For(File, Pieces, _board.Links, facts.Proposals, AcceptedSpecs, facts.StartRequests, facts.TitleOf,
            facts.WrongVerifiers, facts.ClearUpNotice, facts.Underway, Others, [.. ClashWaits(facts.TitleOf), .. facts.OtherWaits],
            facts.OwnerNames);
    }

    private IEnumerable<WaitItem> ClashWaits(Func<string, string> titleOf) => Clashes.Select(clash =>
        new WaitItem(WaitKind.KeepInOneProject,
            $"{titleOf(clash.CardKey)} is named by {string.Join(" and ", clash.Projects)}: keep it in one.", [])
        {
            CardKey = clash.CardKey,
            Subject = titleOf(clash.CardKey),
            Options = clash.Projects,
        });

    /// <summary>Whether a card belongs to it.</summary>
    public bool Owns(string cardKey) => Members.Contains(cardKey);

    /// <summary>The owner's gate of a piece, for the spec on disk now.</summary>
    public OwnerGate GateOf(string slug) =>
        SpecGates.State(SpecGates.SpecOf(Reading, slug), LatestAcceptanceOf(slug), LatestReportOf(slug));

    /// <summary>
    /// Ticks a criterion with its evidence, or unticks it, taking its evidence away. Refused without evidence for a tick, and
    /// when the criterion at that place no longer reads as shown.
    /// </summary>
    /// <param name="objective">Its objective, by number.</param>
    /// <param name="index">Its place there, from 0.</param>
    /// <param name="shown">Its text as the caller saw it.</param>
    /// <param name="ticked">Whether to tick it.</param>
    /// <param name="evidence">What shows it is met.</param>
    public ProjectDecision<CriterionTick> TickCriterion(string objective, int index, string shown, bool ticked, string? evidence)
    {
        if (ticked && string.IsNullOrWhiteSpace(evidence))
        {
            return new ProjectDecision<CriterionTick>(new ProjectRefusal(ProjectRefusalKind.NeedsEvidence));
        }

        return CriterionAsShown(objective, index, shown) is { } refusal
            ? new ProjectDecision<CriterionTick>(refusal)
            : new ProjectDecision<CriterionTick>(new CriterionTick(objective, index, shown, ticked, ticked ? evidence!.Trim() : null));
    }

    /// <summary>
    /// Adds an objective to a phase, at its end or after one of its objectives. Refused for a phase or objective the project
    /// does not have, an objective of another phase, and waiting entries that are not waits on work, one per criterion.
    /// </summary>
    /// <param name="phase">The phase, by number.</param>
    /// <param name="title">Its title.</param>
    /// <param name="criteria">Its criteria.</param>
    /// <param name="waiting">What each criterion waits on, <c>work: &lt;what&gt;</c> or blank, in the same order.</param>
    /// <param name="after">The objective it follows, by number; null for the end of the phase.</param>
    /// <param name="pipeline">Its pipeline; still to be chosen when null.</param>
    /// <param name="state">Its state; the phase's default when null.</param>
    public ProjectDecision<ObjectiveAddition> AddObjective(int phase, string title, IReadOnlyList<string> criteria,
        IReadOnlyList<string>? waiting = null, string? after = null, PipelineKind? pipeline = null, PlanState? state = null)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        if (Waits(criteria, waiting ?? [], out IReadOnlyList<CriterionWaiting?> waits) is { } refused)
        {
            return new ProjectDecision<ObjectiveAddition>(refused);
        }

        if (File.Phases.FirstOrDefault(each => each.Number == phase) is not { } section)
        {
            return new ProjectDecision<ObjectiveAddition>(new ProjectRefusal(ProjectRefusalKind.NoSuchPhase) { Phase = phase });
        }

        if (after is not null && ObjectiveNumbered(after) is null)
        {
            return new ProjectDecision<ObjectiveAddition>(new ProjectRefusal(ProjectRefusalKind.NoSuchObjective) { Objective = after });
        }

        if (after is not null && !section.Objectives.Any(each => each.Number == after))
        {
            return new ProjectDecision<ObjectiveAddition>(new ProjectRefusal(ProjectRefusalKind.NotInPhase) { Objective = after, Phase = phase });
        }

        return new ProjectDecision<ObjectiveAddition>(new ObjectiveAddition(phase, title, criteria, waits)
        {
            After = after,
            Pipeline = pipeline,
            State = state,
        });
    }

    /// <summary>
    /// Adds criteria to an objective, unticked. Refused for none, an objective the project does not have, a criterion the
    /// objective would have twice, and waiting entries that are not waits on work, one per criterion.
    /// </summary>
    /// <param name="objective">The objective, by number.</param>
    /// <param name="criteria">The criteria.</param>
    /// <param name="waiting">What each criterion waits on, <c>work: &lt;what&gt;</c> or blank, in the same order.</param>
    public ProjectDecision<CriteriaAddition> SetCriteria(string objective, IReadOnlyList<string> criteria, IReadOnlyList<string>? waiting = null)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        if (criteria.Count == 0)
        {
            return new ProjectDecision<CriteriaAddition>(new ProjectRefusal(ProjectRefusalKind.NoCriteria));
        }

        if (Waits(criteria, waiting ?? [], out IReadOnlyList<CriterionWaiting?> waits) is { } refused)
        {
            return new ProjectDecision<CriteriaAddition>(refused);
        }

        if (ObjectiveNumbered(objective) is not { } heading)
        {
            return new ProjectDecision<CriteriaAddition>(new ProjectRefusal(ProjectRefusalKind.NoSuchObjective) { Objective = objective });
        }

        List<string> clean = [.. criteria.Select(criterion => criterion.Trim())];

        return clean.FirstOrDefault(criterion => heading.Criteria.Any(each => each.Text == criterion) || clean.Count(each => each == criterion) > 1)
            is { } twice
            ? new ProjectDecision<CriteriaAddition>(new ProjectRefusal(ProjectRefusalKind.CriterionTwice) { Objective = objective, Text = twice })
            : new ProjectDecision<CriteriaAddition>(new CriteriaAddition(objective, criteria, waits));
    }

    /// <summary>Records a new round of requirements. Refused when it names no objective, or one the project does not have.</summary>
    /// <param name="round">The round.</param>
    public ProjectDecision<RoundRecord> RecordRound(RoundRecord round)
    {
        ArgumentNullException.ThrowIfNull(round);

        if (round.Objectives.Count == 0)
        {
            return new ProjectDecision<RoundRecord>(new ProjectRefusal(ProjectRefusalKind.NoObjectivesNamed));
        }

        return round.Objectives.FirstOrDefault(named => ObjectiveNumbered(named) is null) is { } missing
            ? new ProjectDecision<RoundRecord>(new ProjectRefusal(ProjectRefusalKind.NoSuchObjective) { Objective = missing })
            : new ProjectDecision<RoundRecord>(round);
    }

    /// <summary>
    /// Says what a criterion waits on: the owner or someone named, asked a question with its answers; work, saying what; or
    /// no one. Refused for a whom the file cannot hold, work without what, a criterion that no longer reads as shown or is
    /// ticked, a question that cannot be asked, and one the owner has already answered.
    /// </summary>
    /// <param name="objective">Its objective, by number.</param>
    /// <param name="index">Its place there, from 0.</param>
    /// <param name="shown">Its text as the caller saw it.</param>
    /// <param name="ask">Whom it waits on and for what.</param>
    public ProjectDecision<WaitingChange> SetWaiting(string objective, int index, string shown, WaitingRequest ask)
    {
        ArgumentNullException.ThrowIfNull(ask);

        string? who = ask.Who;

        if (!WaitingAsk.IsWritableWho(who) || (who == "work" && ask.What is null))
        {
            return new ProjectDecision<WaitingChange>(new ProjectRefusal(ProjectRefusalKind.NotAWho));
        }

        if (CriterionAsShown(objective, index, shown) is { } changed)
        {
            return new ProjectDecision<WaitingChange>(changed);
        }

        if (who != "none" && ObjectiveNumbered(objective)!.Criteria[index].IsTicked)
        {
            return new ProjectDecision<WaitingChange>(new ProjectRefusal(ProjectRefusalKind.Ticked) { Objective = objective, Criterion = index + 1 });
        }

        if (!ask.IsOnAPerson)
        {
            return new ProjectDecision<WaitingChange>(new WaitingChange(objective, index, shown, who!, ask.What));
        }

        if (!ask.IsAskable)
        {
            return new ProjectDecision<WaitingChange>(new ProjectRefusal(ProjectRefusalKind.NotAQuestion));
        }

        return AnswerTo(ask.Question!) is { } answer
            ? new ProjectDecision<WaitingChange>(new ProjectRefusal(ProjectRefusalKind.AlreadyAnswered) { Text = ask.Question, Answer = answer })
            : new ProjectDecision<WaitingChange>(new WaitingChange(objective, index, shown, who!, WaitingAsk.Words(ask.Question!, ask.Options, null)));
    }

    private static ProjectFileReading Readable(ProjectFileReading reading) => reading.IsReadable
        ? reading
        : throw new ProjectEditRefusedException(new ProjectRefusal(ProjectRefusalKind.DoesNotRead) { Text = reading.Reason });

    private ProjectObjective? ObjectiveNumbered(string number) => File.Objectives.FirstOrDefault(objective => objective.Number == number);

    private ProjectRefusal? CriterionAsShown(string objective, int index, string shown)
    {
        if (ObjectiveNumbered(objective) is not { } heading)
        {
            return new ProjectRefusal(ProjectRefusalKind.NoSuchObjective) { Objective = objective };
        }

        return index >= 0 && index < heading.Criteria.Count && string.Equals(heading.Criteria[index].Text, shown, StringComparison.Ordinal)
            ? null
            : new ProjectRefusal(ProjectRefusalKind.ChangedSince) { Objective = objective, Criterion = index + 1, Text = shown };
    }

    // A criterion written with others may wait on work only: a person is asked through set_waiting, with the question and its
    // answers.
    private static ProjectRefusal? Waits(IReadOnlyList<string> criteria, IReadOnlyList<string> waiting, out IReadOnlyList<CriterionWaiting?> waits)
    {
        waits = [];

        if (waiting.Count > criteria.Count)
        {
            return new ProjectRefusal(ProjectRefusalKind.MoreWaitsThanCriteria);
        }

        List<CriterionWaiting?> read = [];

        foreach (string entry in waiting.Select(each => each.Trim()))
        {
            if (entry.Length == 0)
            {
                read.Add(null);

                continue;
            }

            if (CriterionWaiting.Parse($"{CriterionWaiting.Label} {entry}") is not { } wait)
            {
                return new ProjectRefusal(ProjectRefusalKind.NotAWait) { Text = entry };
            }

            if (wait.OwnerAsks.Count > 0)
            {
                return new ProjectRefusal(ProjectRefusalKind.WaitsOnAPerson) { Text = entry };
            }

            read.Add(wait);
        }

        waits = read;

        return null;
    }

    // The owner's answer to a question, from the Decisions row his answer on the board writes, or null when he has not answered it.
    private string? AnswerTo(string question)
    {
        string row = $"{WaitEdits.AnsweredPrefix}{question} → ";

        return Reading.Text?.Split('\n').Select(line => line.IndexOf(row, StringComparison.OrdinalIgnoreCase) is int at and >= 0 ? line[(at + row.Length)..] : null)
            .OfType<string>().Select(rest => rest.Split('|')[0].Trim()).FirstOrDefault();
    }

    private bool IsNamed(string project) => string.Equals(project, Name, StringComparison.OrdinalIgnoreCase);

    private SpecAcceptance? LatestAcceptanceOf(string slug) => _board.Acceptances.LastOrDefault(acceptance =>
        IsNamed(acceptance.Project) && string.Equals(acceptance.Slug, slug, StringComparison.OrdinalIgnoreCase));

    private ReportedAcceptance? LatestReportOf(string slug) => _board.Reported.LastOrDefault(report =>
        IsNamed(report.Project) && string.Equals(report.Slug, slug, StringComparison.OrdinalIgnoreCase));
}
