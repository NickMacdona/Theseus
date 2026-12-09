using System.Text.Json.Serialization;

namespace Theseus.Core.Walk;

public enum CaseResult
{
    Passed,
    Failed,
    Blocked,
    Skipped,
}

/// <param name="Evidence">A path to a file the session named, stored as given; the file is not copied.</param>
public sealed record CaseRecord(CaseResult Result, string? Note, string? Evidence, DateTimeOffset RecordedUtc);

/// <param name="Earlier">The results this case had before <paramref name="Latest"/>, oldest first.</param>
public sealed record WalkCase(string Name, CaseRecord Latest, IReadOnlyList<CaseRecord> Earlier);

public sealed record CaseCounts(int Passed, int Failed, int Blocked, int Skipped)
{
    public static CaseCounts Of(IReadOnlyList<WalkCase> cases)
    {
        ArgumentNullException.ThrowIfNull(cases);

        return new CaseCounts(
            cases.Count(item => item.Latest.Result == CaseResult.Passed),
            cases.Count(item => item.Latest.Result == CaseResult.Failed),
            cases.Count(item => item.Latest.Result == CaseResult.Blocked),
            cases.Count(item => item.Latest.Result == CaseResult.Skipped));
    }

    public int Total => Passed + Failed + Blocked + Skipped;

    /// <summary>The non-zero counts, for example <c>7 passed, 1 failed, 2 blocked</c>; empty when there are none.</summary>
    public string Text => string.Join(", ", new[]
        {
            (Passed, "passed"),
            (Failed, "failed"),
            (Blocked, "blocked"),
            (Skipped, "skipped"),
        }
        .Where(count => count.Item1 > 0)
        .Select(count => $"{count.Item1} {count.Item2}"));
}

/// <summary>One stay of a card in a pack stage: from entering it to leaving it.</summary>
public sealed record WalkPass(string Stage, DateTimeOffset StartedUtc, DateTimeOffset? EndedUtc, IReadOnlyList<WalkCase> Cases)
{
    [JsonIgnore]
    public bool IsOpen => EndedUtc is null;

    [JsonIgnore]
    public CaseCounts Counts => CaseCounts.Of(Cases);
}

/// <param name="FirstSight">The card was already in the stage when the board first saw it, so nothing was claimed on entry.</param>
/// <param name="ClaimedLocks">
/// The locks this stay claimed, held or waited for; leaving gives back only these. A lock the card
/// held or waited for before entering is not among them.
/// </param>
public sealed record StageEntry(string Stage, DateTimeOffset EnteredUtc, bool FirstSight, IReadOnlyList<string> ClaimedLocks);

/// <summary>What the stage feature keeps per card.</summary>
/// <param name="Lane">The lane the card was in when last seen; null before the first sight and after it is archived.</param>
/// <param name="Entry">The stage the card is in, or null.</param>
/// <param name="Passes">The last few passes, oldest first; the last is open while the card is in a stage.</param>
public sealed record WalkCard(string? Lane, StageEntry? Entry, IReadOnlyList<WalkPass> Passes)
{
    public static WalkCard Unseen { get; } = new(null, null, []);

    [JsonIgnore]
    public WalkPass? CurrentPass => Entry is not null && Passes.Count > 0 && Passes[^1].IsOpen ? Passes[^1] : null;

    [JsonIgnore]
    public IReadOnlyList<WalkPass> PastPasses => [.. Passes.Where(pass => !pass.IsOpen)];
}

public enum StageLockHold
{
    Held,
    Waiting,
    NotHeld,
}

/// <param name="HolderKey">The card holding the lock when this card does not, or null when it is free or held by this card.</param>
/// <param name="Position">The card's place in the waiting list, from 1, when waiting.</param>
public sealed record StageLockView(string Name, StageLockHold Hold, string? HolderKey, string? HolderTitle, int Position);

/// <summary>A card's stage state as the board shows it.</summary>
public sealed record WalkView(string CardKey, StageEntry? Entry, IReadOnlyList<StageLockView> Locks, WalkPass? Current, IReadOnlyList<WalkPass> Past)
{
    public bool LocksNotHeld => Locks.Any(stageLock => stageLock.Hold == StageLockHold.NotHeld);
}
