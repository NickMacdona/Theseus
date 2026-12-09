using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Locks;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Locks;

/// <summary>
/// Reads the locks off the UI thread and shows them in the panel and on the cards. It also checks
/// that the definitions file the guard depends on is still there and readable, since the guard
/// lets commands through unchecked when it is not.
/// </summary>
internal sealed class LocksParticipant(ILocks locks, LockStore store, LocksPanelViewModel panel, TimeZoneInfo zone) : IRefreshParticipant
{
    public const string HoldsSlot = "locks.holds";

    public const string WaitingSlot = "locks.waiting";

    public const int BadgeOrder = 60;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private string _lastNotice = string.Empty;

    public string Name => "locks";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        List<string> problems = [];

        if (await Task.Run(() => GuardProblem(store), cancellationToken).ConfigureAwait(false) is { } guard)
        {
            problems.Add(guard);
        }

        IReadOnlyList<LockState> states = [];

        try
        {
            states = await locks.ListAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (LockFileException exception)
        {
            problems.Add($"The lock state cannot be read, so every command that touches a lock is refused: {exception.Message}");
        }

        string problem = string.Join(" ", problems);
        IReadOnlyList<LockView> views = Views(states, snapshot);
        Dictionary<string, LockBadge> holds = Badges(states, state => state.Holder is { } holder ? [holder.CardKey] : [], "holds", true);
        Dictionary<string, LockBadge> waiting = Badges(states, state => [.. state.Waiting.Select(waiter => waiter.CardKey)], "waiting for", false);

        return surface =>
        {
            panel.Show(views, problem);

            foreach (Workstream card in snapshot.Cards)
            {
                Apply(surface, card.Key, HoldsSlot, holds);
                Apply(surface, card.Key, WaitingSlot, waiting);
            }

            if (problem != _lastNotice)
            {
                _lastNotice = problem;

                if (problem.Length > 0)
                {
                    surface.Notice(problem);
                }
            }
        };
    }

    /// <summary>Why the guard cannot work from the definitions file the board wrote, or null when it can.</summary>
    public static string? GuardProblem(LockStore store)
    {
        ArgumentNullException.ThrowIfNull(store);

        IReadOnlyList<PackLock> written;

        try
        {
            written = LockFiles.ReadDefinitions(store.Paths.DefinitionsFile);
        }
        catch (LockFileException exception)
        {
            return $"The lock guard is not working, so commands that touch a lock are not checked: {exception.Message}.";
        }

        bool same = written.Count == store.Definitions.Count
                    && written.Zip(store.Definitions).All(pair =>
                        pair.First.Name == pair.Second.Name && pair.First.CommandPatterns.SequenceEqual(pair.Second.CommandPatterns));

        return same
            ? null
            : $"The lock guard is not working as the pack says: {store.Paths.DefinitionsFile} no longer holds the pack's locks.";
    }

    private static void Apply(IBoardSurface surface, string cardKey, string slot, Dictionary<string, LockBadge> badges)
    {
        if (badges.TryGetValue(cardKey, out LockBadge? badge))
        {
            surface.SetFacet(cardKey, CardFacet.Badge(slot, BadgeOrder, badge));
        }
        else
        {
            surface.ClearFacet(cardKey, slot);
        }
    }

    private static Dictionary<string, LockBadge> Badges(
        IReadOnlyList<LockState> states, Func<LockState, IReadOnlyList<string>> cards, string verb, bool isHolder) =>
        states
            .SelectMany(state => cards(state).Select(card => (Card: card, state.Name)))
            .GroupBy(entry => entry.Card, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => new LockBadge($"{verb} {string.Join(", ", group.Select(entry => entry.Name))}", isHolder),
                StringComparer.OrdinalIgnoreCase);

    private IReadOnlyList<LockView> Views(IReadOnlyList<LockState> states, BoardSnapshot snapshot)
    {
        Dictionary<string, Workstream> cards = new(StringComparer.OrdinalIgnoreCase);

        foreach (Workstream card in snapshot.Cards)
        {
            cards.TryAdd(card.Key, card);
        }

        HashSet<string> live = new(snapshot.Sessions.Select(session => session.SessionId), StringComparer.OrdinalIgnoreCase);

        string Title(string key, string stored) => cards.TryGetValue(key, out Workstream? card) ? card.Title : stored;

        List<LockView> views = [];

        foreach (LockState state in states)
        {
            bool running = state.Holder is { } holder
                           && ((holder.SessionId is { } session && live.Contains(session))
                               || (cards.TryGetValue(holder.CardKey, out Workstream? card) && !card.IsArchived
                                   && card.LastSessionId is { } last && live.Contains(last)));

            string holderText = state.Holder is { } held
                ? $"Held by {LockText.Card(held.CardKey, Title(held.CardKey, held.CardTitle))} since {LockText.When(held.SinceUtc, snapshot.NowUtc, zone)}"
                : "Free";

            List<LockCandidate> candidates =
            [
                .. state.Waiting.Select((waiter, index) =>
                    new LockCandidate(waiter.CardKey, Title(waiter.CardKey, waiter.CardTitle), $"{Title(waiter.CardKey, waiter.CardTitle)} (waiting, number {index + 1})")),
            ];

            candidates.AddRange(snapshot.Cards
                .Where(card => !card.IsArchived && !state.IsHeldBy(card.Key) && state.PositionOf(card.Key) == 0)
                .OrderBy(card => card.Title, StringComparer.CurrentCultureIgnoreCase)
                .Select(card => new LockCandidate(card.Key, card.Title, card.Title)));

            views.Add(new LockView(
                state,
                running,
                holderText,
                [.. state.Waiting.Select((waiter, index) => $"{index + 1}. {LockText.Card(waiter.CardKey, Title(waiter.CardKey, waiter.CardTitle))}")],
                candidates));
        }

        return views;
    }
}
