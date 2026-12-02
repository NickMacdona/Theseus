namespace Theseus.Model.Colour;

/// <summary>
/// The colours a project can be given (decision 7, 2026-11-21): a palette of its own, none of them a workstream colour,
/// so a project card never shares a colour with a card. Deeper than the workstream band, each reads as a stripe and a mark
/// on the light and the dark board alike, and carries white words as a tab's fill. Sixteen (Nigel, 2026-11-29: "more
/// colours"), so a board of many projects can still give each its own: the first eight, the widest apart, are given first,
/// and the second eight, each ordered by hue, fill between them.
/// </summary>
public static class ProjectColourPalette
{
    /// <summary>The palette: the first eight by hue, then the second eight by hue.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        "#9B2C3C",
        "#A0521A",
        "#7A6A00",
        "#2F7D32",
        "#00796B",
        "#1F5FA8",
        "#5E4BB0",
        "#8E3A86",
        "#6B4830",
        "#36652A",
        "#14532D",
        "#00566B",
        "#3F6E8C",
        "#6B2FA0",
        "#B0186A",
        "#A64B69",
    ];

    /// <summary>Whether a colour belongs to the palette, ignoring case.</summary>
    public static bool Contains(string hex) =>
        All.Any(colour => string.Equals(colour, hex, StringComparison.OrdinalIgnoreCase));
}
