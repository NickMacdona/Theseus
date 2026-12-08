namespace Theseus.Core.Refresh;

/// <summary>Runs work on the UI thread, as a seam so the pipeline is testable without a window.</summary>
public interface IUiDispatcher
{
    /// <summary>Completes when the action has run; faults with whatever it threw.</summary>
    Task InvokeAsync(Action action, CancellationToken cancellationToken);
}
