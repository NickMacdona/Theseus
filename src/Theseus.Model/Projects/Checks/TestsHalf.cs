namespace Theseus.Model.Projects;

/// <summary>What the Tests card reported for one pass.</summary>
/// <param name="Card">The Tests card's key.</param>
/// <param name="Commit">The commit it tested.</param>
/// <param name="Run">How many tests ran.</param>
/// <param name="Failed">How many failed.</param>
/// <param name="Failures">The failures, by name with their message, or empty.</param>
/// <param name="Scenarios">Each hidden scenario that names the step, with its verdict only.</param>
/// <param name="AtUtc">When it reported.</param>
public sealed record TestsHalf(
    string Card,
    string Commit,
    int Run,
    int Failed,
    string Failures,
    IReadOnlyList<ScenarioVerdict> Scenarios,
    DateTimeOffset AtUtc)
{
    /// <summary>Whether every test and every scenario passed.</summary>
    public bool Passed => Failed == 0 && Scenarios.All(scenario => scenario.Passed);
}
