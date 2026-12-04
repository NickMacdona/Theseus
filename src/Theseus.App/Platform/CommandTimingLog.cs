using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Theseus.App.Platform;

/// <summary>
/// Writes the time of every button and menu item pressed in a window: how long the press held the window's thread, and
/// how long after it its effect was drawn. Each is named as a screen reader names it.
/// </summary>
/// <param name="information">Writes a line at Information.</param>
/// <param name="warning">Writes a line at Warning, for a press that held the thread too long.</param>
public sealed class CommandTimingLog(Action<string, object?[]> information, Action<string, object?[]> warning)
{
    private const string Line = "Command {Command} took {Milliseconds:0} ms on the window's thread; drawn {Drawn:0} ms after the press";
    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(250);

    /// <summary>Times every press inside <paramref name="root"/>.</summary>
    public void Watch(UIElement root)
    {
        ArgumentNullException.ThrowIfNull(root);

        root.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(Pressed), handledEventsToo: true);
        root.AddHandler(MenuItem.ClickEvent, new RoutedEventHandler(Pressed), handledEventsToo: true);
    }

    // A press's command runs after its Click is raised, within the same dispatch; an operation at Send runs straight after
    // that dispatch ends, and one at Background only once what it changed has been drawn.
    private void Pressed(object sender, RoutedEventArgs e)
    {
        long pressed = Stopwatch.GetTimestamp();
        string name = NameOf(e.OriginalSource as FrameworkElement);
        Dispatcher dispatcher = ((DispatcherObject)sender).Dispatcher;

        dispatcher.BeginInvoke(() =>
        {
            TimeSpan held = Stopwatch.GetElapsedTime(pressed);
            dispatcher.BeginInvoke(() => Log(name, held, Stopwatch.GetElapsedTime(pressed)), DispatcherPriority.Background);
        }, DispatcherPriority.Send);
    }

    private void Log(string name, TimeSpan held, TimeSpan drawn) =>
        (held > Budget ? warning : information)(Line, [name, held.TotalMilliseconds, drawn.TotalMilliseconds]);

    private static string NameOf(FrameworkElement? element) => element switch
    {
        null => "an unnamed control",
        _ when AutomationProperties.GetName(element) is { Length: > 0 } automation => automation,
        HeaderedItemsControl { Header: string header } => header.Replace("_", string.Empty, StringComparison.Ordinal),
        ContentControl { Content: string content } => content.Replace("_", string.Empty, StringComparison.Ordinal),
        { ToolTip: string tip } => tip,
        { Name.Length: > 0 } => element.Name,
        _ => element.GetType().Name,
    };
}
