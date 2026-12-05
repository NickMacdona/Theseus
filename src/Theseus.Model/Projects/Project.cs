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
        (StageNodeState.Done or StageNodeState.DoneNoRecord or StageNodeState.NotNeeded or StageNodeState.Answered or StageNodeState.HandedOn))];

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

    private bool IsNamed(string project) => string.Equals(project, Name, StringComparison.OrdinalIgnoreCase);

    private SpecAcceptance? LatestAcceptanceOf(string slug) => _board.Acceptances.LastOrDefault(acceptance =>
        IsNamed(acceptance.Project) && string.Equals(acceptance.Slug, slug, StringComparison.OrdinalIgnoreCase));

    private ReportedAcceptance? LatestReportOf(string slug) => _board.Reported.LastOrDefault(report =>
        IsNamed(report.Project) && string.Equals(report.Slug, slug, StringComparison.OrdinalIgnoreCase));
}
