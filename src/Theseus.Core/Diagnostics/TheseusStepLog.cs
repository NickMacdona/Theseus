namespace Theseus.Core.Diagnostics;

/// <summary>
/// Writes timings to the application log: each step at Debug, one Information line per pass, and each UI stall at
/// Information, so a slow start or a frozen board names its cause (architecture remediation R0.4, 2026-12-01).
/// </summary>
public sealed class TheseusStepLog : IStepLog
{
    /// <inheritdoc />
    public void Step(string? pass, StepTime step)
    {
        ArgumentNullException.ThrowIfNull(step);

        TheseusLog.Debug("{Pass}: {Step} took {Milliseconds:0.0} ms", pass ?? "Step", step.Name, step.Took.TotalMilliseconds);
    }

    /// <inheritdoc />
    public void Pass(string pass, TimeSpan took, IReadOnlyList<StepTime> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        TheseusLog.Information("{Pass} took {Milliseconds:0} ms: {Steps}", pass, took.TotalMilliseconds,
            string.Join(", ", steps.Select(step => $"{step.Name} {step.Took.TotalMilliseconds:0}")));
    }

    /// <inheritdoc />
    public void Stall(TimeSpan lag, StepTime? step)
    {
        if (step is null)
        {
            TheseusLog.Information("The board did not respond for {Milliseconds:0} ms, outside any timed step", lag.TotalMilliseconds);
        }
        else
        {
            TheseusLog.Information(
                "The board did not respond for {Milliseconds:0} ms; the longest step meanwhile was {Step}, {StepMilliseconds:0} ms",
                lag.TotalMilliseconds, step.Name, step.Took.TotalMilliseconds);
        }
    }
}
