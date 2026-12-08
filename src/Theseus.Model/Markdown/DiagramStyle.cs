using System.Globalization;

namespace Theseus.Model.Markdown;

/// <summary>How diagrams are drawn: the theme, the screen's scale and, under a contrast theme, its colours.</summary>
/// <param name="Theme">The theme.</param>
/// <param name="Scale">Device pixels per pixel of the diagram, from the screen's scale.</param>
public sealed record DiagramStyle(DiagramTheme Theme, double Scale)
{
    /// <summary>The page colour under a contrast theme, as #rrggbb.</summary>
    public string Background { get; init; } = "#ffffff";

    /// <summary>The text and line colour under a contrast theme, as #rrggbb.</summary>
    public string Foreground { get; init; } = "#000000";

    /// <summary>The highlight colour under a contrast theme, as #rrggbb.</summary>
    public string Accent { get; init; } = "#0000ff";

    /// <summary>What distinguishes one style's pictures from another's, for keeping them apart.</summary>
    public string Key => string.Create(CultureInfo.InvariantCulture,
        $"{Theme}|{Math.Round(Scale, 2):0.00}|{(Theme == DiagramTheme.HighContrast ? $"{Background}|{Foreground}|{Accent}" : string.Empty)}");
}
