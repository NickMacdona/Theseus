using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Theseus.App.Services;
using Theseus.Model.Markdown;

namespace Theseus.App.Markdown;

/// <summary>Reads the style diagrams are drawn in from where they are shown: its theme, and its screen's scale.</summary>
public sealed class DiagramStyleReading
{
    /// <summary>The style for an element, or for the application's light or dark theme at the system's scale when there is none.</summary>
    /// <param name="element">Where the diagram is shown, or null.</param>
    /// <param name="text">The theme's primary text brush there, or null to look it up.</param>
    public DiagramStyle Of(FrameworkElement? element, Brush? text = null)
    {
        double scale = element is null ? 1 : VisualTreeHelper.GetDpi(element).DpiScaleX;

        if (ThemeApplier.IsHighContrast())
        {
            return new DiagramStyle(DiagramTheme.HighContrast, scale)
            {
                Background = Hex(SystemColors.WindowColor),
                Foreground = Hex(SystemColors.WindowTextColor),
                Accent = Hex(SystemColors.HighlightColor),
            };
        }

        Brush? brush = text ?? (element?.TryFindResource("TextFillColorPrimaryBrush") ?? Application.Current?.TryFindResource("TextFillColorPrimaryBrush")) as Brush;
        bool dark = brush is SolidColorBrush { Color: Color colour } && (0.2126 * colour.R + 0.7152 * colour.G + 0.0722 * colour.B) > 128;

        return new DiagramStyle(dark ? DiagramTheme.Dark : DiagramTheme.Light, scale);
    }

    private static string Hex(Color colour) => string.Create(CultureInfo.InvariantCulture, $"#{colour.R:x2}{colour.G:x2}{colour.B:x2}");
}
