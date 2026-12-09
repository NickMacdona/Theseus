using Theseus.Core.Events;
using Theseus.Core.Mailbox;

namespace Theseus.Core.Links;

/// <summary>The words a blocked card's session and the card logs are given. Each states what is now true; none says what to do.</summary>
public static class LinkTexts
{
    public const int MaxTitleLength = 120;

    public static string PullRequestCleared(PullRequestRecord merged, int stillOpen) =>
        Cap($"Blocker cleared: {Lower(Named(merged.State))} merged into {Target(merged.State)}{As(merged.State)}. {Remaining(stillOpen)}");

    public static string CardCleared(LinkBlocker blocker, PullRequestRecord last, int stillOpen) =>
        Cap($"Blocker cleared: every pull request watched by {CardPhrase(blocker)} has merged (the last was "
            + $"{Lower(Named(last.State))}, merged into {Target(last.State)}{As(last.State)}). {Remaining(stillOpen)}");

    public static string OwnerCleared(string blocker, int stillOpen) =>
        Cap($"Blocker cleared by the owner: {blocker}. {Remaining(stillOpen)}");

    public static string PullRequestAbandoned(PullRequestRecord abandoned) =>
        Cap($"Blocking {Lower(Named(abandoned.State))} was abandoned. The block stays in place.");

    public static string CardPullRequestAbandoned(LinkBlocker blocker, PullRequestRecord abandoned) =>
        Cap($"{Named(abandoned.State)}, watched by blocking {CardPhrase(blocker)}, was abandoned. The block stays in place.");

    public static string Remaining(int stillOpen) => stillOpen switch
    {
        0 => "This card has no open blockers.",
        1 => "This card has 1 other open blocker.",
        _ => $"This card has {stillOpen} other open blockers.",
    };

    /// <summary>The blocker in words: a card by title and key, a pull request by what the ledger knows of it.</summary>
    public static string Blocker(LinkBlocker blocker, PullRequestRecord? record) =>
        blocker.IsCard ? CardPhrase(blocker)
        : record is null ? $"the pull request at {blocker.Target}"
        : Lower(Named(record.State));

    public static string CardPhrase(LinkBlocker blocker) => Card(blocker.Title ?? blocker.Target, blocker.Target);

    public static string Card(string title, string key) => $"card \"{title}\" ({key})";

    public static string Linked(BlockLink link, string blocker) =>
        Cap($"{Capital(Card(link.CardTitle, link.Card))} is blocked by {blocker}."
            + (link.Reason is { Length: > 0 } reason ? $" Reason: {reason}" : string.Empty));

    public static string Cleared(BlockLink link, string blocker, string closure) =>
        Cap($"{Capital(Card(link.CardTitle, link.Card))} is no longer blocked by {blocker}: {closure}.");

    public static string Withdrawn(BlockLink link, string blocker, string by) =>
        Cap($"The link that had {Card(link.CardTitle, link.Card)} blocked by {blocker} was withdrawn by {by}.");

    public static string MergeClosure(PullRequestRecord merged) =>
        $"{Lower(Named(merged.State))} merged into {Target(merged.State)}{As(merged.State)}";

    public static string Named(PullRequestState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        string title = state.PullRequest.Title.ReplaceLineEndings(" ").Trim();

        if (title.Length > MaxTitleLength)
        {
            title = title[..MaxTitleLength] + "...";
        }

        return title.Length == 0
            ? $"Pull request {state.PullRequest.Id} in repo {state.Repo}"
            : $"Pull request {state.PullRequest.Id} \"{title}\" in repo {state.Repo}";
    }

    private static string Target(PullRequestState state) => PullRequestUrl.BranchName(state.PullRequest.TargetBranch);

    private static string As(PullRequestState state) =>
        state.MergeCommit is { Length: > 0 } merge ? $" as {Commits.Short(merge)}" : string.Empty;

    private static string Lower(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    private static string Cap(string text) =>
        text.Length <= SessionMessage.MaxTextLength ? text : text[..SessionMessage.MaxTextLength];
}
