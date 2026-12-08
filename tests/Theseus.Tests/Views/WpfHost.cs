using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Theseus.Tests.Views;

/// <summary>
/// One STA thread for every test that loads XAML, with the application's resources merged into a
/// plain <see cref="Application"/>. WPF allows one Application per process and ties it to the
/// thread that made it, so the tests share this one and take turns on it.
///
/// Never the application's own class: WPF raises Startup on whatever Application the dispatcher
/// runs under, and the real one's startup claims the single-instance lock, opens the data folder
/// and starts the tool server.
/// </summary>
internal static class WpfHost
{
    private static readonly Lazy<Dispatcher> Ui = new(Start, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly BindingErrors Errors = new();

    /// <summary>The one dictionary App.xaml merges; merging the same file keeps this host in step with it.</summary>
    private static readonly Uri ApplicationResources =
        new("/Theseus;component/Views/ApplicationResources.xaml", UriKind.Relative);

    /// <summary>Runs on the UI thread and rethrows whatever it throws, assertion failures included.</summary>
    public static void Run(Action action) => Ui.Value.Invoke(action);

    public static T Run<T>(Func<T> action) => Ui.Value.Invoke(action);

    /// <summary>Lays an element out at a size without showing it, which builds its visual tree.</summary>
    public static void Layout(FrameworkElement element, double width = 1400, double height = 760)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
        Pump();
        element.UpdateLayout();
    }

    /// <summary>Lets queued bindings and layout run.</summary>
    public static void Pump() =>
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    public static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);

        for (int index = 0; index < count; index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T deeper in Descendants<T>(child))
            {
                yield return deeper;
            }
        }
    }

    /// <summary>Every piece of text drawn under an element that is itself visible.</summary>
    public static IReadOnlyList<string> VisibleText(DependencyObject root) =>
    [
        .. Descendants<System.Windows.Controls.TextBlock>(root)
            .Where(block => block.IsVisible || IsVisibleWithoutAWindow(block))
            .Select(block => block.Text),
    ];

    /// <summary>Starts collecting binding errors; the returned list fills as they are raised.</summary>
    public static IReadOnlyList<string> WatchBindingErrors()
    {
        Errors.Messages.Clear();

        return Errors.Messages;
    }

    // IsVisible needs a presentation source, which an unshown window does not have; the Visibility
    // chain says the same thing without one.
    private static bool IsVisibleWithoutAWindow(DependencyObject element)
    {
        for (DependencyObject? current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static Dispatcher Start()
    {
        TaskCompletionSource<Dispatcher> ready = new();

        Thread thread = new(() =>
        {
            try
            {
                Application application = new() { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = ApplicationResources });

                PresentationTraceSources.Refresh();
                PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
                PresentationTraceSources.DataBindingSource.Listeners.Add(Errors);

                ready.SetResult(Dispatcher.CurrentDispatcher);
            }
            catch (Exception exception)
            {
                ready.SetException(exception);

                return;
            }

            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "WPF test host",
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        return ready.Task.GetAwaiter().GetResult();
    }

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Messages { get; } = [];

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
            if (!string.IsNullOrWhiteSpace(message))
            {
                Messages.Add(message);
            }
        }
    }
}
