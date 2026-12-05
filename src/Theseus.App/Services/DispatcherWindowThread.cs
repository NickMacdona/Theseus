using System.Windows.Threading;

namespace Theseus.App.Services;

/// <summary>The window's own thread, through its dispatcher's queue.</summary>
public sealed class DispatcherWindowThread : IWindowThread
{
    private readonly Dispatcher _dispatcher;

    /// <summary>Creates it over the window's dispatcher.</summary>
    public DispatcherWindowThread(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <inheritdoc />
    public Task<T> Run<T>(Func<T> work) => _dispatcher.InvokeAsync(work).Task;
}
