namespace Theseus.App.ViewModels;

/// <summary>
/// A step whose reading can be done away from the window's thread: <see cref="Prepare"/> runs on the window's thread and
/// takes what the reading needs from the view models; the reading it gives back touches no view model and runs on any
/// thread; the apply that gives back runs on the window's thread again.
/// </summary>
public interface IReadingStep : IReconcileStep
{
    /// <summary>Takes the reading's inputs, and gives the reading, which gives the apply.</summary>
    Func<Action> Prepare();
}
