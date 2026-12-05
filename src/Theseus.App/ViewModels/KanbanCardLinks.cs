using Theseus.Model.CiStatus;

namespace Theseus.App.ViewModels;

/// <summary>
/// What a kanban card links to from its board card (projects-kanban spec AC 17): the branch line, the CI status with its
/// rows, the pull requests and the Jira items, all as the main board's card already has them, so nothing is read twice.
/// </summary>
/// <param name="Branch">The board card's branch line, or empty.</param>
/// <param name="BranchToolTip">Its tooltip.</param>
/// <param name="CiText">The status button's words, such as "PR 41 · ✓ CI passed"; empty with none.</param>
/// <param name="CiState">The worst CI state, which colours it.</param>
/// <param name="CiRows">The status rows, each opening its pull request or run.</param>
/// <param name="PullRequests">The pull requests.</param>
/// <param name="Jira">The Jira items.</param>
public sealed record KanbanCardLinks(
    string Branch,
    string BranchToolTip,
    string CiText,
    CiState CiState,
    IReadOnlyList<CardItemRow> CiRows,
    IReadOnlyList<CardItemRow> PullRequests,
    IReadOnlyList<CardItemRow> Jira)
{
    /// <summary>A card with no board card behind it.</summary>
    public static KanbanCardLinks None { get; } = new(string.Empty, string.Empty, string.Empty, CiState.NotRead, [], [], []);

    /// <summary>The links of a board card.</summary>
    public static KanbanCardLinks Of(WorkstreamCardViewModel card)
    {
        ArgumentNullException.ThrowIfNull(card);

        return new KanbanCardLinks(card.Branch, card.BranchTooltip, card.StatusButtonText, card.StatusState, card.StatusItems,
            card.PullRequestItems, card.JiraItems);
    }

    /// <summary>Whether another shows the same links, so a card keeps its drawing.</summary>
    internal bool ShowsSameAs(KanbanCardLinks other) =>
        Branch == other.Branch && BranchToolTip == other.BranchToolTip && CiText == other.CiText && CiState == other.CiState
        && SameRows(CiRows, other.CiRows) && SameRows(PullRequests, other.PullRequests) && SameRows(Jira, other.Jira);

    private static bool SameRows(IReadOnlyList<CardItemRow> rows, IReadOnlyList<CardItemRow> others) =>
        rows.Select(row => (row.Display, row.Url)).SequenceEqual(others.Select(row => (row.Display, row.Url)));
}
