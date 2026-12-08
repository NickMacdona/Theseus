namespace Theseus.Model.Markdown;

/// <summary>What drawing one diagram gave: its picture, or the parser's message when it does not draw.</summary>
public sealed record DiagramDrawing
{
    /// <summary>The picture, as PNG at the style's scale; empty when it did not draw.</summary>
    public byte[] Png { get; init; } = [];

    /// <summary>The same picture as SVG, for print; empty when it did not draw.</summary>
    public string Svg { get; init; } = string.Empty;

    /// <summary>Its width in the diagram's own pixels, before the screen's scale.</summary>
    public double Width { get; init; }

    /// <summary>Its height in the diagram's own pixels, before the screen's scale.</summary>
    public double Height { get; init; }

    /// <summary>Why it did not draw, in the parser's words; null when it drew.</summary>
    public string? Error { get; init; }

    /// <summary>Whether it drew.</summary>
    public bool IsDrawn => Error is null && Png.Length > 0;
}
