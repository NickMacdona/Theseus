namespace Theseus.Model.Reporting;

/// <summary>One work item in the standup, or one card on no work item, with where it stands and what moved.</summary>
/// <param name="Heading">The key or PR and title, or the card's title.</param>
/// <param name="Now">Where it stands now, from records only.</param>
/// <param name="Objectives">The objective each of its cards serves, with criteria ticked.</param>
/// <param name="Parts">Each card's movement.</param>
/// <param name="Latest">Its latest movement, by which items are ordered.</param>
public sealed record StandupItem(
    StandupHeading Heading,
    StandupLine? Now,
    IReadOnlyList<StandupLine> Objectives,
    IReadOnlyList<StandupPart> Parts,
    DateTimeOffset Latest)
{
    /// <summary>Every line of the item, heading excepted, in reading order.</summary>
    public IEnumerable<StandupLine> Lines =>
        (Now is null ? [] : new[] { Now }).Concat(Objectives).Concat(Parts.SelectMany(part => part.Lines));
}
