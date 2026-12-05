namespace Theseus.Model.Primitives;

/// <summary>Text as a pane shows it, with the box it is drawn in, in the pane's own units.</summary>
/// <param name="Text">The text, as it is copied.</param>
/// <param name="Left">Where its box starts, across.</param>
/// <param name="Top">Where its box starts, down.</param>
/// <param name="Right">Where its box ends, across.</param>
/// <param name="Bottom">Where its box ends, down.</param>
public sealed record PlacedText(string Text, double Left, double Top, double Right, double Bottom);
