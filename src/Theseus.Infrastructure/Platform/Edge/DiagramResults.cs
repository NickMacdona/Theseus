using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Theseus.Model.Markdown;

namespace Theseus.Infrastructure.Platform.Edge;

/// <summary>
/// Reads the drawings out of Edge's dump of the drawing page. What comes back is treated as untrusted: each picture must
/// be a PNG, and every picture and drawing is of bounded size.
/// </summary>
public sealed partial class DiagramResults
{
    /// <summary>The most pixels on a picture's side; the page draws no larger.</summary>
    public const int LargestSide = 8192;

    private const int LargestPng = 48 * 1024 * 1024;
    private const int LargestSvg = 16 * 1024 * 1024;
    private const int LargestError = 4000;
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>One drawing per diagram, in order.</summary>
    /// <exception cref="DiagramDrawingUnavailableException">The page gave no results, or results that are not drawings.</exception>
    public IReadOnlyList<DiagramDrawing> Read(string dump, int expected)
    {
        if (Marker().Match(dump ?? string.Empty) is not { Success: true } found)
        {
            throw new DiagramDrawingUnavailableException("Edge finished without drawing the diagrams.");
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(found.Groups[1].Value)));
            List<DiagramDrawing> drawings = [.. document.RootElement.EnumerateArray().Select(Drawing)];

            return drawings.Count == expected
                ? drawings
                : throw new DiagramDrawingUnavailableException($"Edge drew {drawings.Count} diagrams of {expected}.");
        }
        catch (Exception unreadable) when (unreadable is FormatException or JsonException or InvalidOperationException)
        {
            throw new DiagramDrawingUnavailableException("Edge's drawings could not be read.", unreadable);
        }
    }

    private static DiagramDrawing Drawing(JsonElement result)
    {
        if (result.TryGetProperty("error", out JsonElement error))
        {
            string message = error.GetString() ?? string.Empty;

            return new DiagramDrawing { Error = message.Length > LargestError ? message[..LargestError] : message };
        }

        string png = result.GetProperty("png").GetString() ?? string.Empty;
        string svg = result.GetProperty("svg").GetString() ?? string.Empty;
        double width = result.GetProperty("width").GetDouble();
        double height = result.GetProperty("height").GetDouble();

        if (png.Length > LargestPng / 3 * 4 + 4 || svg.Length > LargestSvg || width is <= 0 or > 1_000_000 || height is <= 0 or > 1_000_000)
        {
            return new DiagramDrawing { Error = "The drawing is larger than Theseus shows." };
        }

        byte[] picture = Convert.FromBase64String(png);

        return IsPicture(picture)
            ? new DiagramDrawing { Png = picture, Svg = svg, Width = width, Height = height }
            : new DiagramDrawing { Error = "The drawing did not give a picture Theseus can show." };
    }

    private static bool IsPicture(byte[] png)
    {
        if (png.Length < 24 || !png.AsSpan(0, 8).SequenceEqual(PngSignature))
        {
            return false;
        }

        uint width = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16, 4));
        uint height = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20, 4));

        return width is > 0 and <= LargestSide && height is > 0 and <= LargestSide;
    }

    [GeneratedRegex("THESEUS-DIAGRAMS:([A-Za-z0-9+/=]*):END")]
    private static partial Regex Marker();
}
