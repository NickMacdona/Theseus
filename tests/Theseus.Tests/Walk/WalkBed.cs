using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Locks;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Walk;
using Theseus.Tests.Inbox;

namespace Theseus.Tests.Walk;

/// <summary>The stage service over real card files in a temp folder, with fake locks, a fake stage lookup and a clock the test moves.</summary>
internal sealed class WalkBed : IDisposable
{
    public const string Stack = "sample-stack";
    public const string Browser = "sample-browser";

    public static readonly IReadOnlyList<string> Lanes = ["Doing", "Walk", "Review", "Plain", "Done"];

    public static readonly LockCard CardA = new("card-a", "Card A");
    public static readonly LockCard CardB = new("card-b", "Card B");

    public WalkBed()
    {
        Root = Path.Combine(Path.GetTempPath(), $"theseus-walk-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Root);
        CardsRoot = Path.Combine(Root, "cards");
        Clock = new MovableClock(new DateTimeOffset(2030, 1, 2, 9, 0, 0, TimeSpan.Zero));
        Kinds = new MessageKinds();
        Kinds.Register(WalkService.Kind);
        Mailbox = new FileSessionMailbox(Path.Combine(Root, "mailbox"), Kinds);
        Log = new CardLog(CardsRoot);
        Store = new CardDataStore(CardsRoot);
        Locks = new FakeLocks([Stack, Browser]);
        Stages = new FakeStages(
            new StageFacts("Walk", [Stack, Browser], []),
            new StageFacts("Review", [Stack], []),
            new StageFacts("Plain", [], []));
        Service = NewService();
    }

    public string Root { get; }

    public string CardsRoot { get; }

    public MovableClock Clock { get; }

    public MessageKinds Kinds { get; }

    public FileSessionMailbox Mailbox { get; }

    public CardLog Log { get; }

    public CardDataStore Store { get; }

    public FakeLocks Locks { get; }

    public FakeStages Stages { get; }

    public WalkService Service { get; private set; }

    public WalkService NewService() => Service = new WalkService(Stages, Locks, Store, Log, Mailbox, Kinds, Clock);

    public static Workstream Card(LockCard card, string lane, bool archived = false) =>
        new(card.Key, card.Title, "#208DD7", false, @"C:\work", [], "Carry on.", 0, lane, false, false, archived, null, [], null,
            DateTimeOffset.UnixEpoch);

    /// <summary>One refresh with the cards in these lanes, a minute after the last, so what it tells sorts after what the last told.</summary>
    public Task<IReadOnlyList<WalkView>> ObserveAsync(params Workstream[] cards)
    {
        Clock.Advance(TimeSpan.FromMinutes(1));

        return Service.ObserveAsync(cards, Lanes, CancellationToken.None);
    }

    public IReadOnlyList<string> Told(LockCard card) =>
        [.. Mailbox.Pending(card.Key).Where(message => message.Kind == WalkService.Kind.Kind).Select(message => message.Text)];

    public async Task<IReadOnlyList<CardLogEntry>> LogAsync(LockCard card)
    {
        List<CardLogEntry> entries = [];

        await foreach (CardLogEntry entry in Log.ReadAsync(card.Key, CancellationToken.None))
        {
            entries.Add(entry);
        }

        return entries;
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

internal sealed class FakeStages(params StageFacts[] stages) : IPackStages
{
    public IReadOnlyList<StageFacts> All { get; } = stages;

    public StageFacts? StageFor(string? laneName) => All.FirstOrDefault(stage => BoardLanes.Same(stage.Name, laneName));
}

/// <summary>Locks in memory with the semantics of the real ones, recording every change asked of them.</summary>
internal sealed class FakeLocks(IReadOnlyList<string> names) : ILocks
{
    private readonly Dictionary<string, LockState> _states = names.ToDictionary(name => name, LockState.Free, StringComparer.OrdinalIgnoreCase);

    public List<string> Calls { get; } = [];

    public IReadOnlyList<string> Names { get; } = names;

    public LockState State(string name) => _states[name];

    public Task<IReadOnlyList<LockState>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LockState>>([.. Names.Select(name => _states[name])]);

    public Task<IReadOnlyList<string>> CardRemovedAsync(string cardKey, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<string>> HeldByAsync(string cardKey, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>([.. Names.Where(name => _states[name].IsHeldBy(cardKey))]);

    public Task<LockClaim> ClaimAsync(string name, LockCard card, string? sessionId, CancellationToken cancellationToken)
    {
        Calls.Add($"claim {name} {card.Key}");

        if (!_states.TryGetValue(name, out LockState? state))
        {
            return Task.FromResult(new LockClaim("unknown", null, LockClaimResult.Waiting, 0, $"There is no lock named \"{name}\"."));
        }

        if (state.IsHeldBy(card.Key))
        {
            return Task.FromResult(new LockClaim("already", state, LockClaimResult.AlreadyHeld, 0));
        }

        if (state.Holder is null)
        {
            _states[name] = state with { Holder = new LockHolder(card.Key, card.Title, sessionId, DateTimeOffset.UnixEpoch) };

            return Task.FromResult(new LockClaim("acquired", _states[name], LockClaimResult.Acquired, 0));
        }

        if (state.PositionOf(card.Key) == 0)
        {
            _states[name] = state with { Waiting = [.. state.Waiting, new LockWaiter(card.Key, card.Title, DateTimeOffset.UnixEpoch)] };
        }

        return Task.FromResult(new LockClaim("waiting", _states[name], LockClaimResult.Waiting, _states[name].PositionOf(card.Key)));
    }

    public Task<LockOutcome> ReleaseAsync(string name, string cardKey, CancellationToken cancellationToken)
    {
        Calls.Add($"release {name} {cardKey}");
        LockState state = _states[name];

        if (!state.IsHeldBy(cardKey))
        {
            return LeaveWaitingListAsync(name, cardKey, cancellationToken);
        }

        _states[name] = state.Waiting.Count == 0
            ? state with { Holder = null }
            : state with
            {
                Holder = new LockHolder(state.Waiting[0].CardKey, state.Waiting[0].CardTitle, null, DateTimeOffset.UnixEpoch),
                Waiting = [.. state.Waiting.Skip(1)],
            };

        return Task.FromResult(new LockOutcome("released", _states[name]));
    }

    public Task<LockOutcome> LeaveWaitingListAsync(string name, string cardKey, CancellationToken cancellationToken)
    {
        Calls.Add($"leave {name} {cardKey}");
        LockState state = _states[name];
        _states[name] = state with { Waiting = [.. state.Waiting.Where(waiter => !LockCard.SameKey(waiter.CardKey, cardKey))] };

        return Task.FromResult(new LockOutcome("left", _states[name]));
    }

    public Task<LockOutcome> ReleaseByOwnerAsync(string name, CancellationToken cancellationToken)
    {
        Calls.Add($"owner-release {name}");
        _states[name] = _states[name] with { Holder = null };

        return Task.FromResult(new LockOutcome("released", _states[name]));
    }

    public Task<LockOutcome> HandOverAsync(string name, LockCard to, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The stage feature never hands a lock over.");
}
