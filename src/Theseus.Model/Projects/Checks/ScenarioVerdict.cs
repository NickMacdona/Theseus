namespace Theseus.Model.Projects;

/// <summary>
/// A hidden scenario's result as the building card may see it: its name, pass or fail, and one line. Its steps and
/// details stay in the holdout's results folder.
/// </summary>
/// <param name="Name">The scenario's name.</param>
/// <param name="Passed">Whether it passed.</param>
/// <param name="Reason">One line of reason.</param>
public sealed record ScenarioVerdict(string Name, bool Passed, string Reason);
