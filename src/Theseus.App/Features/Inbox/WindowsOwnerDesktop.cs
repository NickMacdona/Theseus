using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;

namespace Theseus.App.Features.Inbox;

/// <summary>
/// The real desktop: the main window's taskbar button and a notification area icon. The window is
/// made after the feature modules register, so it is attached once it exists and whatever was
/// asked for before then is applied to it.
/// </summary>
internal sealed class WindowsOwnerDesktop : IOwnerDesktop
{
    private Window? _window;
    private WindowState _restoreTo = WindowState.Normal;
    private string? _overlay;

    public bool IsWindowActive => _window is { IsActive: true } window && window.WindowState != WindowState.Minimized;

    public void Attach(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        _window = window;
        _restoreTo = window.WindowState == WindowState.Minimized ? WindowState.Normal : window.WindowState;
        window.StateChanged += (_, _) =>
        {
            if (window.WindowState != WindowState.Minimized)
            {
                _restoreTo = window.WindowState;
            }
        };
        window.TaskbarItemInfo ??= new TaskbarItemInfo();
        ApplyOverlay();
    }

    public void BringWindowToFront()
    {
        Window window = _window ?? throw new InvalidOperationException("The main window was asked to come to the front before it was attached.");

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = _restoreTo;
        }

        window.Show();
        window.Activate();

        // Activate alone can leave the window behind the one in front when Windows withholds the foreground.
        window.Topmost = true;
        window.Topmost = false;
        window.Focus();
    }

    public void ShowTaskbarOverlay(string? text)
    {
        _overlay = text;
        ApplyOverlay();
    }

    public ITrayNotifier StartNotifier(Action opened) => new TrayNotifier(opened);

    private void ApplyOverlay()
    {
        if (_window?.TaskbarItemInfo is not { } taskbar)
        {
            return;
        }

        taskbar.Overlay = _overlay is null ? null : Render(_window, _overlay);
    }

    private static DrawingImage Render(Window window, string text)
    {
        Brush fill = (Brush)window.FindResource("AccentFillColorDefaultBrush");
        Brush ink = (Brush)window.FindResource("TextOnAccentFillColorPrimaryBrush");
        double pixelsPerDip = VisualTreeHelper.GetDpi(window).PixelsPerDip;
        FormattedText label = new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            text.Length > 1 ? 9 : 11, ink, pixelsPerDip);

        DrawingGroup drawing = new();

        using (DrawingContext context = drawing.Open())
        {
            context.DrawEllipse(fill, null, new Point(8, 8), 8, 8);
            context.DrawText(label, new Point(8 - (label.Width / 2), 8 - (label.Height / 2)));
        }

        DrawingImage image = new(drawing);
        image.Freeze();

        return image;
    }
}
