using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Theseus.Model.Markdown;

namespace Theseus.Infrastructure.Platform.Edge;

/// <summary>
/// Keeps every drawing on disk, by a hash of the diagram's text, the style and the Mermaid release, so a diagram is drawn
/// once and shown from the kept picture after that; only the diagrams not kept are sent to be drawn, in one batch.
/// </summary>
public sealed class KeptDiagramDrawing : IDiagramDrawing
{
    private readonly IDiagramDrawing _inner;
    private readonly string _folder;
    private readonly string _release;

    /// <summary>Creates the keeping over the drawing it keeps.</summary>
    /// <param name="inner">What draws a diagram not yet kept.</param>
    /// <param name="folder">Where the pictures are kept.</param>
    /// <param name="release">The Mermaid release drawing them; a new release draws everything again.</param>
    public KeptDiagramDrawing(IDiagramDrawing inner, string folder, string release)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _folder = folder ?? throw new ArgumentNullException(nameof(folder));
        _release = release ?? throw new ArgumentNullException(nameof(release));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DiagramDrawing>> DrawAsync(IReadOnlyList<string> diagrams, DiagramStyle style, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(diagrams);
        ArgumentNullException.ThrowIfNull(style);

        string[] keys = [.. diagrams.Select(text => KeyOf(text, style))];
        DiagramDrawing?[] drawings = [.. keys.Select(Kept)];
        List<int> missing = [.. Enumerable.Range(0, diagrams.Count).Where(index => drawings[index] is null)];

        if (missing.Count > 0)
        {
            List<string> unique = [.. missing.Select(index => diagrams[index]).Distinct(StringComparer.Ordinal)];
            IReadOnlyList<DiagramDrawing> drawn = await _inner.DrawAsync(unique, style, cancellation).ConfigureAwait(false);
            Dictionary<string, DiagramDrawing> byText = unique.Zip(drawn).ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.Ordinal);

            foreach (int index in missing)
            {
                drawings[index] = byText[diagrams[index]];
                Keep(keys[index], byText[diagrams[index]]);
            }
        }

        return [.. drawings.OfType<DiagramDrawing>()];
    }

    /// <summary>The name a diagram's drawing is kept under in a style.</summary>
    public string KeyOf(string text, DiagramStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{_release}\n{style.Key}\n{text.Replace("\r\n", "\n", StringComparison.Ordinal)}")));
    }

    private DiagramDrawing? Kept(string key)
    {
        string about = Path.Combine(_folder, key + ".json");

        try
        {
            if (!File.Exists(about))
            {
                return null;
            }

            KeptAbout? kept = JsonSerializer.Deserialize<KeptAbout>(File.ReadAllText(about));

            if (kept is null)
            {
                return null;
            }

            if (kept.Error is not null)
            {
                return new DiagramDrawing { Error = kept.Error };
            }

            string png = Path.Combine(_folder, key + ".png");
            string svg = Path.Combine(_folder, key + ".svg");

            return File.Exists(png) && File.Exists(svg)
                ? new DiagramDrawing { Png = File.ReadAllBytes(png), Svg = File.ReadAllText(svg), Width = kept.Width, Height = kept.Height }
                : null;
        }
        catch (Exception unreadable) when (unreadable is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Keep(string key, DiagramDrawing drawing)
    {
        try
        {
            Directory.CreateDirectory(_folder);

            if (drawing.IsDrawn)
            {
                Replace(Path.Combine(_folder, key + ".png"), path => File.WriteAllBytes(path, drawing.Png));
                Replace(Path.Combine(_folder, key + ".svg"), path => File.WriteAllText(path, drawing.Svg));
            }

            // Written last, so a picture is never read before it is whole.
            Replace(Path.Combine(_folder, key + ".json"), path => File.WriteAllText(path,
                JsonSerializer.Serialize(new KeptAbout(drawing.IsDrawn ? null : drawing.Error ?? string.Empty, drawing.Width, drawing.Height))));
        }
        catch (Exception unwritable) when (unwritable is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void Replace(string path, Action<string> write)
    {
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        write(temporary);
        File.Move(temporary, path, overwrite: true);
    }

    private sealed record KeptAbout(string? Error, double Width, double Height);
}
