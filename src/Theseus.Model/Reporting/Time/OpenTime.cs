namespace Theseus.Model.Reporting.Time;

/// <summary>
/// How long one card's sessions were open on one day: the old day report's figure, kept as the Open measure until the new
/// Today view has been checked against it (SUGGESTIONS.md section 2, changed by review).
/// </summary>
/// <param name="Card">The card's key.</param>
/// <param name="CardTitle">What the card is called.</param>
/// <param name="Project">The card's project, or null.</param>
/// <param name="Area">The board row, or null.</param>
/// <param name="Day">The day.</param>
/// <param name="Worked">Session-open time within the day.</param>
public sealed record OpenTime(string Card, string CardTitle, string? Project, string? Area, DateOnly Day, TimeSpan Worked)
{
    /// <summary>Its ISO week.</summary>
    public string Week => TimeFact.IsoWeekOf(Day);
}
