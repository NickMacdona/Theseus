namespace Theseus.ViewModels.Ports;

/// <summary>
/// Queues work onto the thread that owns the window, so a view model never reaches for a WPF dispatcher itself and a
/// test can run the queued work when it chooses.
/// </summary>
public interface IUiDispatcher
{
    /// <summary>Runs <paramref name="action"/> on the UI thread, at normal priority.</summary>
    void Post(Action action);

    /// <summary>Runs <paramref name="action"/> on the UI thread once what is queued now has been laid out.</summary>
    void PostAfterLayout(Action action);

    /// <summary>Runs <paramref name="action"/> on the UI thread when nothing more urgent is waiting.</summary>
    void PostWhenIdle(Action action);
}
