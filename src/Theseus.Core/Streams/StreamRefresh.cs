using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Refresh;

namespace Theseus.Core.Streams;

/// <summary>The branch chip on a card. Only plain values, so an unchanged chip compares equal and is not redrawn.</summary>
/// <param name="BranchesDiffer">A worktree is on a branch other than the card's, or they disagree among themselves.</param>
/// <param name="HasChanges">A worktree has uncommitted changes or untracked files.</param>
/// <param name="Detail">One line per repository, for the tooltip.</param>
public sealed record StreamBadge(string Branch, bool BranchesDiffer, bool HasChanges, bool HasProblem, string Detail)
{
    public string Text => BranchesDiffer ? $"{Branch} - branches differ" : Branch;
}

/// <summary>Sets and clears the branch chips; shared by the participants so a card's chip has one writer.</summary>
public sealed class StreamFacets(StreamBook book)
{
    public const string Slot = "stream.branch";

    public const int Order = 10;

    private readonly HashSet<string> _shown = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _noticed = new(StringComparer.Ordinal);

    public static StreamBadge? BadgeFor(CardStream stream, Func<string, WorktreeState?> stateOf, string? problem)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(stateOf);

        if (stream.Repos.Count == 0)
        {
            return null;
        }

        List<WorktreeState> made = [];
        List<string> lines = [];

        foreach (StreamRepo repo in stream.Repos)
        {
            WorktreeState? state = stateOf(repo.Worktree);
            lines.Add($"{repo.Name}: {state?.Describe() ?? "not read yet"}");

            if (state is { Exists: true })
            {
                made.Add(state);
            }
        }

        bool differ = made.Any(state => state.Branch != stream.Branch && (state.Branch is not null || state.IsKnown));
        bool changes = made.Any(state => state.Status is { IsClean: false });

        if (problem is not null)
        {
            lines.Add(problem);
        }

        return new StreamBadge(stream.Branch, differ, changes, problem is not null, string.Join(Environment.NewLine, lines));
    }

    /// <summary>Call on the UI thread.</summary>
    public void Apply(IBoardSurface surface, IReadOnlyList<Workstream> cards)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(cards);

        HashSet<string> now = new(StringComparer.OrdinalIgnoreCase);

        foreach (Workstream card in cards)
        {
            if (book.Stream(card.Key) is not { } stream)
            {
                continue;
            }

            string? problem = book.Problem(card.Key);

            if (BadgeFor(stream, book.State, problem) is { } badge)
            {
                surface.SetFacet(card.Key, CardFacet.Badge(Slot, Order, badge));
                now.Add(card.Key);
            }

            if (problem is not null && _noticed.Add($"{card.Key}\n{problem}"))
            {
                surface.Notice($"{card.Title}: {problem}");
            }
        }

        foreach (string gone in _shown.Where(key => !now.Contains(key)))
        {
            surface.ClearFacet(gone, Slot);
        }

        _shown.Clear();
        _shown.UnionWith(now);
    }
}

/// <summary>
/// Reads git for every card's worktrees and lists the orphaned ones. Costly, so it runs at most
/// every <see cref="Interval"/>, bounded by <see cref="StreamService.MaxConcurrentGit"/>, and a
/// slow repository shows as unknown rather than holding the refresh.
/// </summary>
public sealed class StreamStatusParticipant(
    StreamService service,
    StreamFacets facets,
    Action<IReadOnlyList<OrphanWorktree>, IReadOnlyList<RemovalCandidate>> orphansGathered) : IRefreshParticipant
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    public string Name => "stream status";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        StreamBook book = service.Book;
        book.SetCards(snapshot.Cards);
        await service.LoadStreamsAsync(cancellationToken).ConfigureAwait(false);

        IReadOnlyDictionary<string, CardStream> streams = book.Streams;
        IEnumerable<string> worktrees = snapshot.Cards
            .Where(card => !card.IsArchived)
            .SelectMany(card => streams.GetValueOrDefault(card.Key)?.Repos ?? [])
            .Select(repo => repo.Worktree);

        await service.ReadStatesAsync(worktrees, cancellationToken).ConfigureAwait(false);

        IReadOnlyList<OrphanWorktree> orphans = await service.OrphansAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<RemovalCandidate> candidates = await service.OrphanCandidatesAsync(orphans, cancellationToken).ConfigureAwait(false);

        return surface =>
        {
            facets.Apply(surface, snapshot.Cards);
            orphansGathered(orphans, candidates);
        };
    }
}

/// <summary>Redraws the chips from what is already known, on every refresh: no git, no files.</summary>
public sealed class StreamBadgeParticipant(StreamBook book, StreamFacets facets) : IRefreshParticipant
{
    public string Name => "stream badges";

    public TimeSpan MinimumInterval => TimeSpan.Zero;

    public Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        book.SetCards(snapshot.Cards);

        return Task.FromResult<Action<IBoardSurface>>(surface => facets.Apply(surface, snapshot.Cards));
    }
}

/// <summary>Says one thing once on the board; and, when given a load, keeps the streams read for the launch check.</summary>
public sealed class StreamNoticeParticipant(string text, Func<CancellationToken, Task>? load) : IRefreshParticipant
{
    private bool _said;

    public string Name => "stream";

    public TimeSpan MinimumInterval => StreamStatusParticipant.Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        if (load is not null)
        {
            await load(cancellationToken).ConfigureAwait(false);
        }

        return surface =>
        {
            if (!_said)
            {
                _said = true;
                surface.Notice(text);
            }
        };
    }
}
