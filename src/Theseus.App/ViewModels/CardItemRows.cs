using Theseus.Model.Domain;
using Theseus.Model.Repos;

namespace Theseus.App.ViewModels;

/// <summary>Builds a card's drop-down rows from what the board knows and what its sessions recorded.</summary>
public static class CardItemRows
{
    /// <summary>
    /// Every Jira key the card carries, then any a session recorded that it does not, each with the
    /// title a session gave it.
    /// </summary>
    public static IReadOnlyList<CardItemRow> Jira(IReadOnlyList<string> keys, IReadOnlyList<WorkItem> recorded, string? jiraBaseUrl,
        Func<string, string?>? titleOf = null)
    {
        Dictionary<string, WorkItem> mine = recorded.Where(item => item.Kind == WorkItemKind.Jira)
            .ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> all = keys.Concat(mine.Keys).Distinct(StringComparer.OrdinalIgnoreCase);

        return [.. all.Select(key =>
        {
            WorkItem? item = mine.GetValueOrDefault(key);

            string? url = item?.Url ?? JiraSite.IssueUrl(jiraBaseUrl, key);

            return new CardItemRow(key, item?.Title ?? titleOf?.Invoke(key), url, opensAt: OpensAt(key, url));
        })];
    }

    // The tooltip names the host the key opens on, never a host written into the product (W54, checklist G156).
    private static string? OpensAt(string key, string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? address) ? $"Open {key} in Jira at {address.Host}" : null;

    /// <summary>The pull requests the card's prompt names, then any a session recorded, with titles.</summary>
    public static IReadOnlyList<CardItemRow> PullRequests(IReadOnlyList<PullRequestLink> mentioned, IReadOnlyList<WorkItem> recorded,
        Func<string, string?>? titleOf = null)
    {
        Dictionary<string, WorkItem> titles = recorded.Where(item => item.Kind == WorkItemKind.PullRequest)
            .ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
        List<CardItemRow> rows = mentioned.Select(link =>
        {
            string number = link.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            WorkItem? item = titles.GetValueOrDefault(number);

            return new CardItemRow($"PR {link.Number}", item?.Title ?? titleOf?.Invoke(number), item?.Url ?? link.Url, link.Note);
        }).ToList();

        HashSet<string> named = mentioned.Select(link => link.Number.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        rows.AddRange(titles.Values.Where(item => !named.Contains(item.Id))
            .Select(item => new CardItemRow($"PR {item.Id}", item.Title, item.Url)));

        return rows;
    }
}
