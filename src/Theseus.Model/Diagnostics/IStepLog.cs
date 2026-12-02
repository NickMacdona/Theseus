namespace Theseus.Model.Diagnostics;

/// <summary>Where the step timer and the UI-lag heartbeat write what they measured.</summary>
public interface IStepLog
{
    /// <summary>One step finished, inside the named pass, or in none.</summary>
    void Step(string? pass, StepTime step);

    /// <summary>A pass finished: its total and the steps directly inside it, in order.</summary>
    void Pass(string pass, TimeSpan took, IReadOnlyList<StepTime> steps);

    /// <summary>The UI thread answered late, and the step that held it longest meanwhile, if it was a timed one.</summary>
    void Stall(TimeSpan lag, StepTime? step);
}
