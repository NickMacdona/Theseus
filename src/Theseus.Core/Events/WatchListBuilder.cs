using Theseus.Core.Cards;
using Theseus.Core.Domain;

namespace Theseus.Core.Events;

/// <summary>
/// A card's branch and repos as another feature stores them, in the card's <c>stream</c> section.
/// Read through this feature's own shape, so nothing here depends on the feature that writes it.
/// </summary>
public sealed record StreamCardSection(string? Branch, IReadOnlyList<StreamCardRepo>? Repos);

public sealed record StreamCardRepo(string? Name, string? RemoteUrl, string? Worktree);

/// <summary>
/// Works out what each card on the board contributes to the watch list: the pull requests its
/// prompt mentions, and its branch and repos when the card has them stored. Does file I/O, so it
/// runs off the UI thread.
/// </summary>
public sealed class WatchListBuilder
{
    public const string StreamSection = "stream";

    private readonly Func<Workstream, IReadOnlyList<PullRequestLink>> _resolve;
    private readonly ICardDataStore _data;
    private readonly CardWatchStore _store;
    private readonly Dictionary<string, Resolved> _resolved = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="resolve">Finds the pull requests a card's prompt mentions and where they live.</param>
    public WatchListBuilder(
        Func<Workstream, IReadOnlyList<PullRequestLink>> resolve, ICardDataStore data, CardWatchStore store)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(store);

        _resolve = resolve;
        _data = data;
        _store = store;
    }

    public async Task<IReadOnlyList<CardWatchInputs>> BuildAsync(
        IReadOnlyList<Workstream> cards, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cards);

        List<Workstream> onBoard = [.. cards.Where(card => !card.IsArchived)];
        List<CardWatchInputs> inputs = [];

        _store.Retain([.. onBoard.Select(card => card.Key)]);

        foreach (string gone in _resolved.Keys.Except(onBoard.Select(card => card.Key), StringComparer.OrdinalIgnoreCase).ToList())
        {
            _resolved.Remove(gone);
        }

        foreach (Workstream card in onBoard)
        {
            await _store.GetAsync(card.Key, cancellationToken).ConfigureAwait(false);

            StreamCardSection? stream = await _data
                .ReadAsync<StreamCardSection>(card.Key, StreamSection, cancellationToken)
                .ConfigureAwait(false);

            string? branch = PullRequestUrl.BranchName(stream?.Branch) is { Length: > 0 } name ? name : null;
            List<WatchedRepo> repos =
            [
                .. (stream?.Repos ?? [])
                    .Where(repo => !string.IsNullOrWhiteSpace(repo.Name) && !string.IsNullOrWhiteSpace(repo.RemoteUrl))
                    .Select(repo => new WatchedRepo(repo.Name!, repo.RemoteUrl!)),
            ];

            inputs.Add(new CardWatchInputs(card.Key, branch, repos, PromptPullRequests(card)));
        }

        return inputs;
    }

    // Resolving reads the repository's git configuration. The answer is kept while the card's
    // prompt and directories stay the same, unless a mention could not be addressed: then the
    // remote may yet appear, so it is asked again.
    private IReadOnlyList<string> PromptPullRequests(Workstream card)
    {
        string signature = string.Join('\n', [card.Prompt, card.WorkingDirectory, .. card.AddDirectories]);

        if (_resolved.TryGetValue(card.Key, out Resolved? held) && held.Signature == signature)
        {
            return held.Urls;
        }

        IReadOnlyList<PullRequestLink> links = _resolve(card);
        IReadOnlyList<string> urls = [.. links.Select(link => link.Url).OfType<string>()];

        if (urls.Count == links.Count)
        {
            _resolved[card.Key] = new Resolved(signature, urls);
        }

        return urls;
    }

    private sealed record Resolved(string Signature, IReadOnlyList<string> Urls);
}
