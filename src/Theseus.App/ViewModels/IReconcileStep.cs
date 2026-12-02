namespace Theseus.App.ViewModels;

/// <summary>
/// One named step of a refresh, owned by one feature. A feature adds or moves only its own steps; the order of the
/// steps is the order the refresh has always run them in.
/// </summary>
public interface IReconcileStep
{
    /// <summary>The step's name in the timing log and the UI-lag heartbeat.</summary>
    string Name { get; }

    /// <summary>The feature that owns the step, from the closed feature list.</summary>
    string Feature { get; }

    /// <summary>Whether the step only projects state already read into view models, touching no file or process.</summary>
    bool IsProjection { get; }

    /// <summary>Whether the step has anything to do in this pass; a step that has not is neither run nor timed.</summary>
    bool IsDue { get; }

    /// <summary>Does the step's work.</summary>
    void Run();
}
