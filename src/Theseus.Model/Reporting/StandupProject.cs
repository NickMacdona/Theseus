namespace Theseus.Model.Reporting;

/// <summary>One project's part of the standup, or the cards in no project.</summary>
/// <param name="Name">The project's name, or null for the cards in no project.</param>
/// <param name="Title">The project's title, or "Not in a project".</param>
/// <param name="Items">Its work items, newest movement last.</param>
/// <param name="Untracked">Its cards that moved on no single work item, newest movement last.</param>
/// <param name="Summary">How far its objectives have got; empty for the cards in no project.</param>
public sealed record StandupProject(
    string? Name,
    string Title,
    IReadOnlyList<StandupItem> Items,
    IReadOnlyList<StandupItem> Untracked,
    IReadOnlyList<StandupLine> Summary)
{
    /// <summary>What the cards in no project are listed under.</summary>
    public const string NoProjectTitle = "Not in a project";

    /// <summary>Whether anything of it moved in the span; one that did not has only its summary.</summary>
    public bool Moved => Items.Count > 0 || Untracked.Count > 0;

    /// <summary>What a project's cards on no single work item are listed under.</summary>
    public const string UntrackedTitle = "Not on a work item";
}
