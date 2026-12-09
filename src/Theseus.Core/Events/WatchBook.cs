using System.Text.Json.Nodes;

namespace Theseus.Core.Events;

public sealed record WatchedRepo(string Name, string RemoteUrl);

/// <summary>What one card contributes to the watch list, before the addresses its sessions registered are added.</summary>
/// <param name="Branch">The card's branch, when the card has one stored.</param>
/// <param name="PromptPullRequests">Addresses of the pull requests the card's prompt mentions.</param>
public sealed record CardWatchInputs(
    string Card,
    string? Branch,
    IReadOnlyList<WatchedRepo> Repos,
    IReadOnlyList<string> PromptPullRequests);

/// <summary>One card's entry in the watch list.</summary>
public sealed record CardWatch(string Card, string? Branch, IReadOnlyList<WatchedRepo> Repos, IReadOnlyList<string> PullRequests)
{
    public bool IsEmpty => Branch is null && Repos.Count == 0 && PullRequests.Count == 0;

    /// <summary>
    /// Whether the card watches this pull request: by any address the pull request is known under,
    /// or because it was opened from the card's branch in one of the card's repos.
    /// </summary>
    public bool Watches(PullRequestRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (PullRequests.Any(record.IsAt))
        {
            return true;
        }

        return Branch is { Length: > 0 }
               && string.Equals(Branch, PullRequestUrl.BranchName(record.State.PullRequest.SourceBranch), StringComparison.OrdinalIgnoreCase)
               && Repos.Any(repo => string.Equals(repo.Name, record.State.Repo, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// The current watch list: which card watches which pull requests, and the line that tells an event
/// source so. Safe from any thread. <see cref="Changed"/> is raised only when the line differs.
/// </summary>
public sealed class WatchBook
{
    private readonly CardWatchStore _store;
    private readonly Lock _gate = new();
    private IReadOnlyList<CardWatchInputs> _inputs = [];
    private IReadOnlyList<CardWatch> _cards = [];
    private string _line = Line([]);

    public WatchBook(CardWatchStore store)
    {
        ArgumentNullException.ThrowIfNull(store);

        _store = store;
    }

    public event Action? Changed;

    /// <summary>The <c>watch</c> line for an event source's stdin. The latest replaces any sent before.</summary>
    public string WatchLine
    {
        get
        {
            lock (_gate)
            {
                return _line;
            }
        }
    }

    public IReadOnlyList<CardWatch> Cards
    {
        get
        {
            lock (_gate)
            {
                return _cards;
            }
        }
    }

    public CardWatch? Find(string cardKey) =>
        Cards.FirstOrDefault(card => string.Equals(card.Card, cardKey, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<string> CardsWatching(PullRequestRecord record) =>
        [.. Cards.Where(card => card.Watches(record)).Select(card => card.Card)];

    /// <summary>Replaces what the board's cards contribute.</summary>
    public void Replace(IReadOnlyList<CardWatchInputs> inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);

        Rebuild(_ => inputs);
    }

    /// <summary>
    /// Takes in what a card's sessions have registered since the last rebuild. A card the board has
    /// not contributed yet is watched by what it registered alone until the next refresh.
    /// </summary>
    public void Registered(string cardKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);

        Rebuild(inputs => inputs.Any(input => string.Equals(input.Card, cardKey, StringComparison.OrdinalIgnoreCase))
            ? inputs
            : [.. inputs, new CardWatchInputs(cardKey, null, [], [])]);
    }

    public static string Line(IReadOnlyList<CardWatch> cards)
    {
        JsonArray list = [];

        foreach (CardWatch card in cards)
        {
            JsonArray repos = [];

            foreach (WatchedRepo repo in card.Repos)
            {
                repos.Add(new JsonObject { ["name"] = repo.Name, ["remoteUrl"] = repo.RemoteUrl });
            }

            JsonArray pullRequests = [];

            foreach (string url in card.PullRequests)
            {
                pullRequests.Add(url);
            }

            list.Add(new JsonObject
            {
                ["card"] = card.Card,
                ["branch"] = card.Branch,
                ["repos"] = repos,
                ["pullRequests"] = pullRequests,
            });
        }

        return new JsonObject { ["type"] = "watch", ["cards"] = list }.ToJsonString();
    }

    private void Rebuild(Func<IReadOnlyList<CardWatchInputs>, IReadOnlyList<CardWatchInputs>> next)
    {
        bool changed;

        lock (_gate)
        {
            _inputs = next(_inputs);
            _cards =
            [
                .. _inputs
                    .Select(input => new CardWatch(
                        input.Card,
                        input.Branch,
                        input.Repos,
                        [
                            .. input.PromptPullRequests
                                .Concat(_store.Watched(input.Card))
                                .Select(PullRequestUrl.Normalise)
                                .Distinct(StringComparer.OrdinalIgnoreCase),
                        ]))
                    .Where(card => !card.IsEmpty)
                    .OrderBy(card => card.Card, StringComparer.OrdinalIgnoreCase),
            ];

            string line = Line(_cards);

            changed = line != _line;
            _line = line;
        }

        if (changed)
        {
            Changed?.Invoke();
        }
    }
}
