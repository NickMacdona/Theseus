using System.Threading;
using System.Windows.Threading;
using Theseus.Model.Diagnostics;

namespace Theseus.App.Services;

/// <summary>
/// The splash screen's own thread: its window is drawn there, so it shows at once and keeps saying what start-up is doing
/// while the window's thread is busy starting.
/// </summary>
public sealed class StartupSplash
{
    private readonly TaskCompletionSource _shown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Dispatcher? _dispatcher;
    private SplashWindow? _window;

    /// <summary>Shows the splash screen over <paramref name="progress"/>, returning once it is on screen.</summary>
    public StartupSplash(StartupProgress progress)
    {
        Thread thread = new Thread(() => Run(progress)) { IsBackground = true, Name = "Splash screen" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        _shown.Task.Wait(TimeSpan.FromSeconds(5));
    }

    /// <summary>Closes the splash screen and ends its thread; does nothing when it is already closed.</summary>
    public void Close()
    {
        if (_dispatcher is { HasShutdownStarted: false } dispatcher)
        {
            dispatcher.BeginInvoke(() =>
            {
                _window?.Close();
                dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
            });
        }
    }

    private void Run(StartupProgress progress)
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        _window = new SplashWindow(progress);
        _window.Show();
        _shown.TrySetResult();
        Dispatcher.Run();
    }
}
