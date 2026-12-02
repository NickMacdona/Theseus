namespace Theseus.Model.Reporting;

/// <summary>A project as the standup needs it: its name, title and objectives now.</summary>
/// <param name="Name">The project's name, as cards name it.</param>
/// <param name="Title">The project's title.</param>
/// <param name="Objectives">Its objectives, in file order.</param>
public sealed record StandupProjectFacts(string Name, string Title, IReadOnlyList<StandupObjective> Objectives);
