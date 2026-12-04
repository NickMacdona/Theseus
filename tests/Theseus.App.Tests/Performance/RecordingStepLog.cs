using Theseus.Model.Diagnostics;

namespace Theseus.Tests.Performance;

/// <summary>Keeps each pass a step timer logs, for a measurement to report.</summary>
internal sealed class RecordingStepLog : IStepLog
{
    public List<string> Passes { get; } = [];

    public void Step(string? pass, StepTime step)
    {
    }

    public void Pass(string pass, TimeSpan took, IReadOnlyList<StepTime> steps) =>
        Passes.Add($"{pass} took {took.TotalMilliseconds:0} ms: {string.Join(", ", steps.Select(step => $"{step.Name} {step.Took.TotalMilliseconds:0}"))}");

    public void Stall(TimeSpan lag, StepTime? step)
    {
    }
}
