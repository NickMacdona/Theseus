namespace Theseus.Tests.Performance;

/// <summary>One timed operation: what it is called in the budgets file, what to do untimed before each run, and the run.</summary>
internal sealed record Measure(string Name, Action Run)
{
    /// <summary>Done before each run and not timed, such as changing one card on disk before the board reads it.</summary>
    public Action? Before { get; init; }
}
