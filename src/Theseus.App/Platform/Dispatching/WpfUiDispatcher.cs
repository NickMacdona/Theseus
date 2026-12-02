using System.Windows.Threading;
using Theseus.ViewModels.Ports;

namespace Theseus.App.Platform.Dispatching;

/// <summary>The window thread's WPF dispatcher behind <see cref="IUiDispatcher"/>.</summary>
public sealed class WpfUiDispatcher : IUiDispatcher
{
    private readonly Dispatcher _dispatcher;

    /// <summary>Queues onto <paramref name="dispatcher"/>, the one that owns the window.</summary>
    public WpfUiDispatcher(Dispatcher dispatcher) => _dispatcher = dispatcher;

    /// <inheritdoc />
    public void Post(Action action) => _dispatcher.BeginInvoke(action);

    /// <inheritdoc />
    public void PostAfterLayout(Action action) => _dispatcher.BeginInvoke(DispatcherPriority.Loaded, action);

    /// <inheritdoc />
    public void PostWhenIdle(Action action) => _dispatcher.BeginInvoke(DispatcherPriority.Background, action);
}
