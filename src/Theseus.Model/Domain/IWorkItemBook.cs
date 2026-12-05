namespace Theseus.Model.Domain;

/// <summary>The Jira issues and pull requests sessions have recorded against their cards, with titles.</summary>
public interface IWorkItemBook
{
    /// <summary>Raised after a change is saved, on the thread that made it.</summary>
    event EventHandler? Changed;

    /// <summary>What has been recorded for one card, Jira issues first, each in the order recorded.</summary>
    IReadOnlyList<WorkItem> For(string workstream);

    /// <summary>The title an issue or pull request was last given, by any session for any card.</summary>
    string? TitleOf(WorkItemKind kind, string id);

    /// <summary>
    /// Records an item against a card, or updates its title and address if it is there already. A workstream of
    /// <see cref="WorkItem.NoCard"/> records a title alone. Says why not when the id is no use.
    /// </summary>
    string? Record(WorkItem item);
}
