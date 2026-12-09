using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Domain;
using Theseus.Core.Locks;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;

namespace Theseus.Core.Walk;

/// <param name="Refusal">Why nothing was recorded, or null.</param>
public sealed record CaseOutcome(string? Refusal, WalkCase? Case, WalkPass? Pass)
{
    public static CaseOutcome Refused(string refusal) => new(refusal, null, null);
}

/// <summary>
/// A card's stays in pack stages. Moving a card into a stage that holds locks claims them for the
/// card; moving it out gives back what that stay claimed. Each stay is a pass the card's session
/// records cases in. Every change to a card's record goes through one gate, shared by the refresh,
/// the session tools and the owner's actions.
/// </summary>
public sealed class WalkService
{
    public const string Section = "stage-walk";

    public const int MaxPasses = 10;
    public const int MaxCasesPerPass = 200;
    public const int MaxResultsPerCase = 50;
    public const int MaxNameLength = 200;
    public const int MaxNoteLength = 2000;
    public const int MaxEvidenceLength = 1024;

    public static readonly MessageKindInfo Kind = new("stage.locks", MessageUrgency.Normal, DeliverMidTurn: true);

    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);

    private readonly IPackStages _stages;
    private readonly ILocks _locks;
    private readonly ICardDataStore _store;
    private readonly ICardLog _log;
    private readonly ISessionMailbox _mailbox;
    private readonly MessageKinds _kinds;
    private readonly ISystemClock _clock;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, WalkCard> _cards = new(StringComparer.OrdinalIgnoreCase);

    public WalkService(
        IPackStages stages, ILocks locks, ICardDataStore store, ICardLog log, ISessionMailbox mailbox, MessageKinds kinds, ISystemClock clock)
    {
        ArgumentNullException.ThrowIfNull(stages);
        ArgumentNullException.ThrowIfNull(locks);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(mailbox);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(clock);

        _stages = stages;
        _locks = locks;
        _store = store;
        _log = log;
        _mailbox = mailbox;
        _kinds = kinds;
        _clock = clock;
    }

    public static IReadOnlyList<string> ResultNames { get; } = ["passed", "failed", "blocked", "skipped"];

    /// <summary>
    /// Brings each card's record in line with the lane it is in now, claiming and releasing stage
    /// locks for the moves since the last look, and returns the view of every card in a stage.
    /// </summary>
    /// <param name="lanes">The board's lanes, sanitised.</param>
    public async Task<IReadOnlyList<WalkView>> ObserveAsync(
        IReadOnlyList<Workstream> cards, IReadOnlyList<string> lanes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(lanes);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            List<WalkCard> inStage = [];
            List<string> keys = [];

            foreach (Workstream card in cards)
            {
                WalkCard record = await ObserveCardAsync(card, BoardLanes.Resolve(card.Column, lanes), cancellationToken).ConfigureAwait(false);

                if (!card.IsArchived && record.Entry is not null)
                {
                    inStage.Add(record);
                    keys.Add(card.Key);
                }
            }

            if (inStage.Count == 0)
            {
                return [];
            }

            IReadOnlyList<LockState> states = await _locks.ListAsync(cancellationToken).ConfigureAwait(false);

            return [.. inStage.Select((record, index) => View(keys[index], record, states))];
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The card's stage state, whether or not it is in a stage now.</summary>
    public async Task<WalkView> ViewAsync(string cardKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            WalkCard record = await LoadAsync(cardKey, cancellationToken).ConfigureAwait(false);
            IReadOnlyList<LockState> states = record.Entry is null ? [] : await _locks.ListAsync(cancellationToken).ConfigureAwait(false);

            return View(cardKey, record, states);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The owner claims the locks of the stage the card is in that it neither holds nor waits for,
    /// typically for a card that was already in the stage when the board first saw it.
    /// </summary>
    /// <returns>What happened, as told to the card's session; or why nothing did.</returns>
    public async Task<string> ClaimStageLocksAsync(LockCard card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            WalkCard record = await LoadAsync(card.Key, cancellationToken).ConfigureAwait(false);

            if (record.Entry is not { } entry || _stages.StageFor(entry.Stage) is not { } stage)
            {
                return "This card is not in a pack stage.";
            }

            if (stage.HoldsLocks.Count == 0)
            {
                return $"Stage {stage.Name} holds no locks.";
            }

            (IReadOnlyList<string> claimed, IReadOnlyList<string> _, IReadOnlyList<string> parts) =
                await ClaimAsync(card, stage, entry, null, cancellationToken).ConfigureAwait(false);
            string text = WalkText.Claimed(stage.Name, parts);

            await SaveAsync(card.Key, record with { Entry = entry with { FirstSight = false, ClaimedLocks = claimed } }, cancellationToken)
                .ConfigureAwait(false);
            await TellAsync(card.Key, text, cancellationToken).ConfigureAwait(false);

            return text;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<CaseOutcome> RecordCaseAsync(
        string cardKey, string? name, string? result, string? note, string? evidence, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);

        string? refusal = Validate(ref name, result, ref note, ref evidence, out CaseResult parsed);

        if (refusal is not null)
        {
            return CaseOutcome.Refused(refusal);
        }

        if (evidence is not null && !await Task.Run(() => File.Exists(evidence), cancellationToken).ConfigureAwait(false))
        {
            return CaseOutcome.Refused($"The evidence file {evidence} does not exist.");
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            WalkCard record = await LoadAsync(cardKey, cancellationToken).ConfigureAwait(false);

            if (record.CurrentPass is not { } pass)
            {
                return CaseOutcome.Refused(WalkText.NotInStage);
            }

            CaseRecord recorded = new(parsed, note, evidence, _clock.UtcNow);
            int index = IndexOf(pass.Cases, name!);
            WalkCase updated;

            if (index < 0)
            {
                if (pass.Cases.Count >= MaxCasesPerPass)
                {
                    return CaseOutcome.Refused($"This pass already has {MaxCasesPerPass} cases, the most a pass can hold; no new case can be added to it.");
                }

                updated = new WalkCase(name!, recorded, []);
            }
            else
            {
                WalkCase existing = pass.Cases[index];

                if (existing.Earlier.Count + 1 >= MaxResultsPerCase)
                {
                    return CaseOutcome.Refused(
                        $"Case \"{existing.Name}\" already has {MaxResultsPerCase} results in this pass, the most a case can hold; it cannot be recorded again.");
                }

                updated = new WalkCase(existing.Name, recorded, [.. existing.Earlier, existing.Latest]);
            }

            List<WalkCase> cases = [.. pass.Cases];

            if (index < 0)
            {
                cases.Add(updated);
            }
            else
            {
                cases[index] = updated;
            }

            WalkPass after = pass with { Cases = cases };
            await SaveAsync(cardKey, record with { Passes = [.. record.Passes.Take(record.Passes.Count - 1), after] }, cancellationToken)
                .ConfigureAwait(false);

            return new CaseOutcome(null, updated, after);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The card's current pass, or a refusal when it is not in a stage.</summary>
    public async Task<CaseOutcome> CurrentPassAsync(string cardKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cardKey);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            WalkCard record = await LoadAsync(cardKey, cancellationToken).ConfigureAwait(false);

            return record.CurrentPass is { } pass ? new CaseOutcome(null, null, pass) : CaseOutcome.Refused(WalkText.NotInStage);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string? Validate(ref string? name, string? result, ref string? note, ref string? evidence, out CaseResult parsed)
    {
        parsed = CaseResult.Passed;
        name = name?.Trim();
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        evidence = string.IsNullOrWhiteSpace(evidence) ? null : evidence.Trim();

        if (string.IsNullOrEmpty(name))
        {
            return "name is required: the case's name.";
        }

        if (name.Length > MaxNameLength)
        {
            return $"name is {name.Length} characters long; a case's name is at most {MaxNameLength}.";
        }

        int resultIndex = result is null ? -1 : IndexOfName(result.Trim());

        if (resultIndex < 0)
        {
            return $"result must be one of {string.Join(", ", ResultNames)}; it was \"{result}\".";
        }

        parsed = (CaseResult)resultIndex;

        if (note is { Length: > MaxNoteLength })
        {
            return $"note is {note.Length} characters long; a note is at most {MaxNoteLength}. Put a longer account in a file and give its path as evidence.";
        }

        if (evidence is not null)
        {
            if (evidence.Length > MaxEvidenceLength)
            {
                return $"evidence is {evidence.Length} characters long; a path is at most {MaxEvidenceLength}.";
            }

            if (evidence.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !Path.IsPathFullyQualified(evidence))
            {
                return $"evidence must be the full path of a file; \"{evidence}\" is not.";
            }
        }

        return null;
    }

    private static int IndexOfName(string result)
    {
        for (int index = 0; index < ResultNames.Count; index++)
        {
            if (string.Equals(ResultNames[index], result, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    private static int IndexOf(IReadOnlyList<WalkCase> cases, string name)
    {
        for (int index = 0; index < cases.Count; index++)
        {
            if (string.Equals(cases[index].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    private async Task<WalkCard> ObserveCardAsync(Workstream card, string lane, CancellationToken cancellationToken)
    {
        WalkCard stored = await LoadAsync(card.Key, cancellationToken).ConfigureAwait(false);
        DateTimeOffset now = _clock.UtcNow;

        if (card.IsArchived)
        {
            if (stored.Lane is null)
            {
                return stored;
            }

            (WalkCard archived, string? leftOnArchive) = stored.Entry is { } archivedFrom
                ? await LeaveAsync(card, stored, archivedFrom, null, [], now, cancellationToken).ConfigureAwait(false)
                : (stored, null);
            archived = archived with { Lane = null, Entry = null };

            await SaveAsync(card.Key, archived, cancellationToken).ConfigureAwait(false);
            await TellIfAsync(card.Key, leftOnArchive, cancellationToken).ConfigureAwait(false);

            return archived;
        }

        if (stored.Lane is { } previous && BoardLanes.Same(previous, lane))
        {
            return stored;
        }

        StageFacts? stage = _stages.StageFor(lane);

        if (stored.Lane is null)
        {
            WalkCard seen = stored with { Lane = lane, Entry = null };

            if (stage is not null)
            {
                seen = Start(seen, new StageEntry(stage.Name, now, FirstSight: true, []), now);
                TheseusLog.Information("First saw {Card} already in the stage {Stage}; its locks are not claimed", card.Key, stage.Name);
            }

            await SaveAsync(card.Key, seen, cancellationToken).ConfigureAwait(false);

            return seen;
        }

        StageEntry? from = stored.Entry;
        WalkCard next = stored with { Lane = lane };
        StageEntry? entry = null;
        IReadOnlyList<string> carried = [];
        string? entered = null;
        string? left = null;

        if (stage is not null)
        {
            (IReadOnlyList<string> claimed, carried, IReadOnlyList<string> parts) =
                await ClaimAsync(new LockCard(card.Key, card.Title), stage, from, from?.Stage, cancellationToken).ConfigureAwait(false);
            entry = new StageEntry(stage.Name, now, FirstSight: false, claimed);
            entered = stage.HoldsLocks.Count > 0 ? WalkText.Entered(stage.Name, parts) : null;
        }

        if (from is not null)
        {
            (next, left) = await LeaveAsync(card, next, from, stage, carried, now, cancellationToken).ConfigureAwait(false);
        }

        if (entry is not null)
        {
            next = Start(next, entry, now);
        }

        await SaveAsync(card.Key, next, cancellationToken).ConfigureAwait(false);
        // One message per move, so a move between two stages cannot reach the session as "entered" before "left".
        await TellIfAsync(card.Key, left is null ? entered : entered is null ? left : $"{left} {entered}", cancellationToken).ConfigureAwait(false);

        return next;
    }

    /// <summary>
    /// Claims each lock of the stage the card neither holds nor waits for. A lock a previous stay
    /// claimed and the card still holds or waits for is carried over rather than claimed again.
    /// </summary>
    /// <param name="fromStage">The stage being left, named in the text of a carried lock; null when staying.</param>
    private async Task<(IReadOnlyList<string> Claimed, IReadOnlyList<string> Carried, IReadOnlyList<string> Parts)> ClaimAsync(
        LockCard card, StageFacts stage, StageEntry? previous, string? fromStage, CancellationToken cancellationToken)
    {
        List<string> claimed = [];
        List<string> carried = [];
        List<string> parts = [];

        if (stage.HoldsLocks.Count == 0)
        {
            return (claimed, carried, parts);
        }

        IReadOnlyList<LockState> states = await _locks.ListAsync(cancellationToken).ConfigureAwait(false);

        foreach (string name in stage.HoldsLocks)
        {
            LockState? state = Find(states, name);
            bool claimedBefore = previous is not null && previous.ClaimedLocks.Contains(name, StringComparer.OrdinalIgnoreCase);
            int position = state?.PositionOf(card.Key) ?? 0;

            if (state is not null && (state.IsHeldBy(card.Key) || position > 0))
            {
                if (claimedBefore)
                {
                    carried.Add(name);
                    claimed.Add(name);
                    parts.Add(position > 0 ? WalkText.AlreadyWaiting(name, state.Holder, position) : WalkText.StaysHeld(name, fromStage));
                }
                else
                {
                    parts.Add(position > 0 ? WalkText.AlreadyWaiting(name, state.Holder, position) : WalkText.AlreadyHeld(name));
                }

                continue;
            }

            LockClaim claim = await _locks.ClaimAsync(name, card, null, cancellationToken).ConfigureAwait(false);

            if (claim.Refusal is { } refusal)
            {
                parts.Add(WalkText.NotClaimed(name, refusal));

                continue;
            }

            switch (claim.Result)
            {
                case LockClaimResult.Acquired:
                    claimed.Add(name);
                    parts.Add(WalkText.NowHeld(name));
                    await LogAsync(card.Key, "stage.lock-claimed", WalkText.LogClaimed(stage.Name, name), null, cancellationToken).ConfigureAwait(false);
                    break;

                case LockClaimResult.AlreadyHeld:
                    parts.Add(WalkText.AlreadyHeld(name));
                    break;

                default:
                    claimed.Add(name);
                    parts.Add(WalkText.Waiting(name, claim.After!.Holder!, claim.Position));
                    await LogAsync(card.Key, "stage.lock-waiting", WalkText.LogWaiting(stage.Name, name, claim.Position),
                        claim.After.Holder!.CardKey, cancellationToken).ConfigureAwait(false);
                    break;
            }
        }

        return (claimed, carried, parts);
    }

    /// <summary>Gives back what the stay claimed, except what the next stage carries over, and closes its pass.</summary>
    private async Task<(WalkCard Record, string? Text)> LeaveAsync(
        Workstream card, WalkCard record, StageEntry entry, StageFacts? next, IReadOnlyList<string> carried, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string> declared = _stages.StageFor(entry.Stage)?.HoldsLocks ?? [];
        List<string> parts = [];

        if (entry.ClaimedLocks.Count > 0 || declared.Count > 0)
        {
            IReadOnlyList<LockState> states = await _locks.ListAsync(cancellationToken).ConfigureAwait(false);

            foreach (string name in entry.ClaimedLocks)
            {
                if (carried.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    parts.Add(WalkText.KeptForStage(name, next!.Name));

                    continue;
                }

                LockState? state = Find(states, name);

                // The owner moving the card is the authority here; "nothing releases a lock on its own" is about sessions ending.
                if (state is not null && state.IsHeldBy(card.Key))
                {
                    await _locks.ReleaseAsync(name, card.Key, cancellationToken).ConfigureAwait(false);
                    parts.Add(WalkText.Released(name));
                    await LogAsync(card.Key, "stage.lock-released", WalkText.LogReleased(entry.Stage, name), null, cancellationToken).ConfigureAwait(false);
                }
                else if (state is not null && state.PositionOf(card.Key) > 0)
                {
                    await _locks.LeaveWaitingListAsync(name, card.Key, cancellationToken).ConfigureAwait(false);
                    parts.Add(WalkText.LeftWaitingList(name));
                    await LogAsync(card.Key, "stage.lock-left-waiting-list", WalkText.LogLeftWaitingList(entry.Stage, name), null, cancellationToken)
                        .ConfigureAwait(false);
                }
                else
                {
                    parts.Add(WalkText.NoLongerHeld(name));
                }
            }

            foreach (string name in declared.Where(name => !entry.ClaimedLocks.Contains(name, StringComparer.OrdinalIgnoreCase)))
            {
                if (Find(states, name) is { } state && state.IsHeldBy(card.Key))
                {
                    parts.Add(WalkText.KeptUnclaimed(name));
                }
            }

            if (parts.Count == 0)
            {
                parts.Add(WalkText.NothingClaimed);
            }
        }

        List<WalkPass> passes = [.. record.Passes];

        if (passes.Count > 0 && passes[^1].IsOpen)
        {
            passes[^1] = passes[^1] with { EndedUtc = now };
        }

        return (record with { Entry = null, Passes = passes }, parts.Count == 0 ? null : WalkText.Left(entry.Stage, parts));
    }

    private static WalkCard Start(WalkCard record, StageEntry entry, DateTimeOffset now)
    {
        List<WalkPass> passes = [.. record.Passes, new WalkPass(entry.Stage, now, null, [])];

        return record with { Entry = entry, Passes = passes.Count > MaxPasses ? passes[^MaxPasses..] : passes };
    }

    private WalkView View(string cardKey, WalkCard record, IReadOnlyList<LockState> states)
    {
        List<StageLockView> locks = [];

        if (record.Entry is { } entry)
        {
            foreach (string name in _stages.StageFor(entry.Stage)?.HoldsLocks ?? entry.ClaimedLocks)
            {
                LockState? state = Find(states, name);
                int position = state?.PositionOf(cardKey) ?? 0;
                StageLockHold hold = state is not null && state.IsHeldBy(cardKey) ? StageLockHold.Held
                    : position > 0 ? StageLockHold.Waiting
                    : StageLockHold.NotHeld;
                LockHolder? holder = hold == StageLockHold.Held ? null : state?.Holder;

                locks.Add(new StageLockView(name, hold, holder?.CardKey, holder?.CardTitle, position));
            }
        }

        return new WalkView(cardKey, record.Entry, locks, record.CurrentPass, record.PastPasses);
    }

    private static LockState? Find(IReadOnlyList<LockState> states, string name) =>
        states.FirstOrDefault(state => string.Equals(state.Name, name, StringComparison.OrdinalIgnoreCase));

    private async Task<WalkCard> LoadAsync(string cardKey, CancellationToken cancellationToken)
    {
        if (_cards.TryGetValue(cardKey, out WalkCard? known))
        {
            return known;
        }

        WalkCard record = await _store.ReadAsync<WalkCard>(cardKey, Section, cancellationToken).ConfigureAwait(false) ?? WalkCard.Unseen;
        _cards[cardKey] = record;

        return record;
    }

    private async Task SaveAsync(string cardKey, WalkCard record, CancellationToken cancellationToken)
    {
        await _store.WriteAsync(cardKey, Section, record, cancellationToken).ConfigureAwait(false);
        _cards[cardKey] = record;
    }

    private Task TellIfAsync(string cardKey, string? text, CancellationToken cancellationToken) =>
        text is null ? Task.CompletedTask : TellAsync(cardKey, text, cancellationToken);

    private async Task TellAsync(string cardKey, string text, CancellationToken cancellationToken)
    {
        await _mailbox.EnqueueAsync(_kinds.Create(cardKey, null, Kind.Kind, text, _clock.UtcNow, Lifetime), cancellationToken).ConfigureAwait(false);
        TheseusLog.Information("Told {Card}: {Text}", cardKey, text);
    }

    private Task LogAsync(string cardKey, string kind, string text, string? relatedCard, CancellationToken cancellationToken) =>
        _log.AppendAsync(cardKey, new CardLogEntry(_clock.UtcNow, kind, text, relatedCard, null), cancellationToken);
}
