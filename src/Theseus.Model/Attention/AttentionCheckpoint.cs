using Theseus.Model.Persistence;

namespace Theseus.Model.Attention;

/// <summary>
/// <c>attention-open.json</c>: the intervals still open, rewritten every <see cref="Every"/>. Open intervals were
/// held in memory and written only on a clean exit, and 689 of 986 run ends were crashes or kills, so a crash lost all of
/// them. Now it loses at most a minute. The file is a separate one, rewritten whole, so <c>attention.jsonl</c> keeps one
/// line per closed interval and no line of it is ever rewritten.
/// </summary>
public sealed class AttentionCheckpoint
{
    /// <summary>How often what is open is written down.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(60);

    private readonly JsonDocumentStore<AttentionCheckpointState> _store;
    private DateTimeOffset? _written;

    /// <summary>
    /// Creates a checkpoint over a file. One that cannot be read recovers nothing and is written over, since what it held
    /// is at most a minute of time and the next checkpoint replaces it anyway.
    /// </summary>
    public AttentionCheckpoint(string filePath) =>
        _store = new JsonDocumentStore<AttentionCheckpointState>(filePath, "the attention checkpoint", StoreFailureMode.FailClosed);

    /// <summary>Where it is kept.</summary>
    public string FilePath => _store.FilePath;

    /// <summary>Whether a checkpoint is due at this moment.</summary>
    public bool IsDue(DateTimeOffset at) => _written is not { } written || at - written >= Every;

    /// <summary>Writes what is open now.</summary>
    public void Write(IReadOnlyList<AttentionInterval> open, DateTimeOffset at) => Save(new AttentionCheckpointState(at, Closed: false, open));

    /// <summary>Says the sampler stopped cleanly, everything it had open written to the log.</summary>
    public void Close(DateTimeOffset at) => Save(new AttentionCheckpointState(at, Closed: true, []));

    /// <summary>
    /// What the last run left: the intervals it had open, if it ended without closing them, and the stretch from its last
    /// checkpoint to now, in which nothing was measured. Each is given once: the file is rewritten as empty at once.
    /// </summary>
    /// <param name="now">The moment the sampler starts again.</param>
    /// <param name="offset">The UTC offset to stamp on the gap.</param>
    public (IReadOnlyList<AttentionInterval> Intervals, AttentionGap? Gap) Recover(DateTimeOffset now, string? offset)
    {
        AttentionCheckpointState? state = Load();

        if (state is null)
        {
            return ([], null);
        }

        Save(new AttentionCheckpointState(now, Closed: false, []));

        AttentionGap? gap = now > state.At
            ? new AttentionGap(state.At, now, state.Closed ? AttentionGap.NotRunning : AttentionGap.Crashed) { Offset = offset }
            : null;

        return (state.Closed ? [] : [.. state.Open.Where(interval => interval.End > interval.Start)], gap);
    }

    private AttentionCheckpointState? Load() => _store.Load();

    private void Save(AttentionCheckpointState state)
    {
        if (_store.Save(state))
        {
            _written = state.At;
        }
    }
}
