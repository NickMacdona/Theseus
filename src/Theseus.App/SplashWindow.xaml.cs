using System.Windows;
using System.Windows.Threading;
using Theseus.Model.Diagnostics;

namespace Theseus.App;

/// <summary>Shown at once on start, on a thread of its own so it keeps drawing while the start runs: what Theseus is doing.</summary>
public partial class SplashWindow : Window
{
    private readonly StartupProgress _progress;
    private readonly DispatcherTimer _timer;

    /// <summary>Creates the window over the start-up's progress, read four times a second.</summary>
    public SplashWindow(StartupProgress progress)
    {
        _progress = progress;
        InitializeComponent();
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => Redraw(), Dispatcher);
        Redraw();
        Closed += (_, _) => _timer.Stop();
    }

    private void Redraw()
    {
        DoingText.Text = _progress.Line;
        WaitingText.Text = _progress.Waiting;
        WaitingText.Visibility = _progress.Waiting.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
