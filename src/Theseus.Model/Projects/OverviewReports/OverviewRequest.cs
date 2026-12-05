using Theseus.Model.Links;

namespace Theseus.Model.Projects;

/// <summary>What the board and the project view know when an overview report is asked for.</summary>
/// <param name="Reading">The project as read; it must be readable and come from its home folder.</param>
/// <param name="Pieces">Its pieces of work.</param>
/// <param name="Links">Every link on the board.</param>
/// <param name="StateLine">The project view's summary sentence.</param>
/// <param name="Waits">What waits for the user, as the project view lists it.</param>
public sealed record OverviewRequest(
    ProjectFileReading Reading,
    IReadOnlyList<PieceOfWork> Pieces,
    IReadOnlyList<Link> Links,
    string StateLine,
    IReadOnlyList<string> Waits)
{
    /// <summary>What waits on the project's lead rather than the user.</summary>
    public IReadOnlyList<string> ForTheLead { get; init; } = [];

    /// <summary>When the report is made, in the user's time.</summary>
    public DateTimeOffset MadeAt { get; init; }

    /// <summary>Whether the user stopped the project, so nothing moves until it is started again.</summary>
    public bool IsStopped { get; init; }

    /// <summary>The project's home folder.</summary>
    public string Home => Reading.Folder ?? throw new InvalidOperationException($"{Reading.Name} was not read from a home folder.");

    /// <summary>The project's file.</summary>
    public ProjectFile File => Reading.File ?? throw new InvalidOperationException($"{Reading.Name} does not read.");
}
