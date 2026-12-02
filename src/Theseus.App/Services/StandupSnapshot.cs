using Theseus.Model.Projects;

namespace Theseus.App.Services;

/// <summary>What the standup takes from the board on its thread; the records on disk are read later, off it.</summary>
/// <param name="Cards">The board's cards in board order, archived ones after.</param>
/// <param name="Readings">The projects as last read, in board order.</param>
/// <param name="MemberOf">A card's project and slug, by key.</param>
/// <param name="JiraSite">The Jira site's base URL, or null.</param>
public sealed record StandupSnapshot(
    IReadOnlyList<StandupCardSource> Cards,
    IReadOnlyList<ProjectFileReading> Readings,
    Func<string, ProjectMember?> MemberOf,
    string? JiraSite);
