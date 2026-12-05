namespace Theseus.Model.Projects;

/// <summary>Every readable project, each read once from its file and the board, and where every card is among them.</summary>
public sealed class ProjectSet
{
    private readonly Dictionary<string, Project> _byName;

    /// <summary>Reads every project that reads; those that do not are left out.</summary>
    /// <param name="readings">The projects as read.</param>
    /// <param name="members">Which card each project's table names.</param>
    /// <param name="board">What the board knows.</param>
    public ProjectSet(IEnumerable<ProjectFileReading> readings, ProjectMembers members, ProjectBoardFacts board)
    {
        ArgumentNullException.ThrowIfNull(readings);
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(board);

        Dictionary<string, string> checksFor = board.Cards.Where(card => card.ChecksFor is not null)
            .GroupBy(card => card.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().ChecksFor!, StringComparer.OrdinalIgnoreCase);
        Places = new CardPlaces(members, board.Links, checksFor.GetValueOrDefault);
        All = [.. readings.Where(reading => reading.IsReadable).Select(reading => new Project(reading, board, Places))];
        _byName = All.GroupBy(project => project.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Every readable project, in the order read.</summary>
    public IReadOnlyList<Project> All { get; }

    /// <summary>Where every card is.</summary>
    public CardPlaces Places { get; }

    /// <summary>The cards two or more projects name.</summary>
    public IReadOnlyList<ProjectClash> Clashes => Places.Members.CardClashes;

    /// <summary>A readable project by name, or null.</summary>
    public Project? Named(string name) => _byName.GetValueOrDefault(name);
}
