namespace Theseus.Model.Diagnostics;

/// <summary>
/// Writes timings to a log: each step at Debug, one Information line per pass, and each UI stall at Information, so a
/// slow start or a frozen board names its cause (Nigel, 2026-12-01). The log's methods are
/// given rather than called statically, so it can be tested and moved without the static log.
/// </summary>
public sealed class StepLog : IStepLog
{
    private readonly Action<string, object?[]> _debug;
    private readonly Action<string, object?[]> _information;

    /// <summary>Creates a step log over the given Debug and Information writers.</summary>
    public StepLog(Action<string, object?[]> debug, Action<string, object?[]> information)
    {
        _debug = debug;
        _information = information;
    }

    /// <inheritdoc />
    public void Step(string? pass, StepTime step)
    {
        ArgumentNullException.ThrowIfNull(step);

        _debug("{Pass}: {Step} took {Milliseconds:0.0} ms", [pass ?? "Step", step.Name, step.Took.TotalMilliseconds]);
    }

    /// <inheritdoc />
    public void Pass(string pass, TimeSpan took, IReadOnlyList<StepTime> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        _information("{Pass} took {Milliseconds:0} ms: {Steps}",
            [pass, took.TotalMilliseconds, string.Join(", ", steps.Select(step => $"{step.Name} {step.Took.TotalMilliseconds:0}"))]);
    }

    /// <inheritdoc />
    public void Stall(TimeSpan lag, StepTime? step)
    {
        if (step is null)
        {
            _information("The board did not respond for {Milliseconds:0} ms, outside any timed step", [lag.TotalMilliseconds]);
        }
        else
        {
            _information("The board did not respond for {Milliseconds:0} ms; the longest step meanwhile was {Step}, {StepMilliseconds:0} ms",
                [lag.TotalMilliseconds, step.Name, step.Took.TotalMilliseconds]);
        }
    }
}
