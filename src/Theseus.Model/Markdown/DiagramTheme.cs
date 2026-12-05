namespace Theseus.Model.Markdown;

/// <summary>The colours a diagram is drawn in, following the window it is shown in.</summary>
public enum DiagramTheme
{
    /// <summary>Dark lines on a light page.</summary>
    Light,

    /// <summary>Light lines on a dark page.</summary>
    Dark,

    /// <summary>The user's contrast theme: drawn in its own system colours.</summary>
    HighContrast,
}
