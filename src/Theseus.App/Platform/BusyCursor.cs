using System.Windows.Input;
using System.Windows.Threading;

namespace Theseus.App.Platform;

/// <summary>
/// The wait cursor until disposed. The window draws once before the work begins, so a busy line set just before shows
/// rather than freezing with the window.
/// </summary>
public sealed class BusyCursor : IDisposable
{
    private readonly Cursor? _was;

    /// <summary>Shows the wait cursor, and lets the window draw what is waiting to be drawn.</summary>
    public BusyCursor(Dispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);

        _was = Mouse.OverrideCursor;
        Mouse.OverrideCursor = Cursors.Wait;
        dispatcher.Invoke(() => { }, DispatcherPriority.Render);
    }

    /// <inheritdoc />
    public void Dispose() => Mouse.OverrideCursor = _was;
}
