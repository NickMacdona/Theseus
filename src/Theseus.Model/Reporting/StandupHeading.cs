namespace Theseus.Model.Reporting;

/// <summary>An item's heading: a Jira key or "PR 12" and its title, or a card's title when it is on no work item.</summary>
/// <param name="Label">The key, "PR 12", or the card's title.</param>
/// <param name="Title">The item's title, or null for a card's own heading.</param>
/// <param name="Url">Where the item is, or null.</param>
/// <param name="Source">The record the heading came from.</param>
public sealed record StandupHeading(string Label, string? Title, string? Url, string Source);
