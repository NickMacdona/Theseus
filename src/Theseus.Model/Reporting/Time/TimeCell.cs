namespace Theseus.Model.Reporting.Time;

/// <summary>
/// One figure in the table: its number, for an export to write as a number, and its text, as the screen shows it. A
/// figure that does not exist has no number, so an export leaves the cell blank rather than writing 0.
/// </summary>
/// <param name="Value">The number, or null when there is none.</param>
/// <param name="Text">What is shown: the number formatted, "not measured", or empty.</param>
public sealed record TimeCell(double? Value, string Text)
{
    /// <summary>A blank cell.</summary>
    public static TimeCell Blank { get; } = new(null, string.Empty);
}
