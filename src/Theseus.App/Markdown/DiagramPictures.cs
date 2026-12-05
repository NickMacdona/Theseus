using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Theseus.Model.Markdown;

namespace Theseus.App.Markdown;

/// <summary>
/// Where every window's diagrams are drawn. The diagrams asked for while a document is laid out are drawn together, in
/// one batch off the window's thread, and each comes back as a frozen picture any window can show.
/// </summary>
public sealed class DiagramPictures
{
    /// <summary>The key it is found under in the application's resources.</summary>
    public const string ResourceKey = "Theseus.DiagramPictures";

    private readonly IDiagramDrawing _drawing;
    private readonly Dispatcher _dispatcher;
    private readonly Dictionary<DiagramStyle, List<Asked>> _asked = [];
    private bool _isGathering;

    /// <summary>Creates the pictures over what draws them, gathering on a window's dispatcher.</summary>
    public DiagramPictures(IDiagramDrawing drawing, Dispatcher dispatcher)
    {
        _drawing = drawing ?? throw new ArgumentNullException(nameof(drawing));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    /// <summary>A diagram's picture in a style, once drawn. Asked on the window's thread.</summary>
    public Task<DiagramPicture> DrawAsync(string text, DiagramStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);

        TaskCompletionSource<DiagramPicture> done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        if (!_asked.TryGetValue(style, out List<Asked>? asked))
        {
            asked = [];
            _asked[style] = asked;
        }

        asked.Add(new Asked(text ?? string.Empty, done));

        if (!_isGathering)
        {
            _isGathering = true;
            _dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, Send);
        }

        return done.Task;
    }

    private void Send()
    {
        _isGathering = false;
        List<KeyValuePair<DiagramStyle, List<Asked>>> batches = [.. _asked];
        _asked.Clear();

        foreach ((DiagramStyle style, List<Asked> asked) in batches)
        {
            _ = Task.Run(() => DrawBatchAsync(style, asked));
        }
    }

    private async Task DrawBatchAsync(DiagramStyle style, List<Asked> asked)
    {
        try
        {
            IReadOnlyList<DiagramDrawing> drawn = await _drawing.DrawAsync([.. asked.Select(each => each.Text)], style, CancellationToken.None)
                .ConfigureAwait(false);

            foreach ((Asked each, DiagramDrawing drawing) in asked.Zip(drawn))
            {
                each.Done.TrySetResult(PictureOf(drawing));
            }
        }
        catch (DiagramDrawingUnavailableException unavailable)
        {
            Unavailable(asked, unavailable.Message);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or InvalidOperationException
                                           or System.ComponentModel.Win32Exception)
        {
            Unavailable(asked, $"The diagrams could not be drawn: {failed.Message}");
        }
    }

    // Every diagram asked for is answered, so nothing waits on one for ever.
    private static void Unavailable(List<Asked> asked, string why)
    {
        foreach (Asked each in asked)
        {
            each.Done.TrySetResult(new DiagramPicture(null, new DiagramDrawing(), why));
        }
    }

    private static DiagramPicture PictureOf(DiagramDrawing drawing)
    {
        if (!drawing.IsDrawn)
        {
            return new DiagramPicture(null, drawing, null);
        }

        try
        {
            BitmapImage picture = new();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.StreamSource = new MemoryStream(drawing.Png, writable: false);
            picture.EndInit();
            picture.Freeze();

            return new DiagramPicture(picture, drawing, null);
        }
        catch (Exception unreadable) when (unreadable is NotSupportedException or FileFormatException or InvalidOperationException)
        {
            return new DiagramPicture(null, drawing with { Png = [], Error = "The drawing did not give a picture Theseus can show." }, null);
        }
    }

    private sealed record Asked(string Text, TaskCompletionSource<DiagramPicture> Done);
}
