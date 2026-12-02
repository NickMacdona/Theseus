using Theseus.Model.Diagnostics;

namespace Theseus.Tests.Diagnostics;

/// <summary>Keeps what the step timer and the heartbeat would have logged.</summary>
internal sealed class RecordingStepLog : IStepLog
{
    public List<(string? Pass, StepTime Step)> Steps { get; } = [];

    public List<(string Pass, TimeSpan Took, IReadOnlyList<StepTime> Steps)> Passes { get; } = [];

    public List<(TimeSpan Lag, StepTime? Step)> Stalls { get; } = [];

    public void Step(string? pass, StepTime step) => Steps.Add((pass, step));

    public void Pass(string pass, TimeSpan took, IReadOnlyList<StepTime> steps) => Passes.Add((pass, took, steps));

    public void Stall(TimeSpan lag, StepTime? step) => Stalls.Add((lag, step));
}
