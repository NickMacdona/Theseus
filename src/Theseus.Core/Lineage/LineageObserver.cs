using Theseus.Core.Transcripts;

namespace Theseus.Core.Lineage;

/// <summary>
/// Reads each card's session as the follower delivers it: counts its turns, keeps its context size,
/// and records a checkpoint when the conversation is compacted, saving the summary beside the card.
///
/// Everything is written before the call returns, because the follower saves its offsets after the
/// pass and never delivers these lines again. A line delivered twice counts once: turns are counted
/// past the last offset seen, and a checkpoint is keyed on its boundary line.
/// </summary>
public sealed class LineageObserver : ITranscriptObserver
{
    private readonly LineageStore _store;
    private readonly LineageBook _book;
    private readonly Func<string, string?> _cardForSession;

    /// <param name="cardForSession">The card a session belongs to when the board's last refresh did not name it, or null.</param>
    public LineageObserver(LineageStore store, LineageBook book, Func<string, string?> cardForSession)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(cardForSession);

        _store = store;
        _book = book;
        _cardForSession = cardForSession;
    }

    /// <summary>Raised with the card's key after a checkpoint was recorded or its summary saved.</summary>
    public event Action<string>? CheckpointChanged;

    public void OnLines(TranscriptSource source, IReadOnlyList<TranscriptLine> lines)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(lines);

        if (source.IsSubAgent || lines.Count == 0)
        {
            return;
        }

        string? cardKey = _book.CardForSession(source.SessionId) ?? _cardForSession(source.SessionId);

        if (cardKey is null)
        {
            return;
        }

        bool checkpointChanged = false;
        CardLineage written = _store.UpdateAsync(cardKey, lineage =>
        {
            (CardLineage changed, bool touched) = Apply(cardKey, source.SessionId, lineage, lines);
            checkpointChanged = touched;

            return changed;
        }, CancellationToken.None).GetAwaiter().GetResult();

        _book.Put(cardKey, written);

        if (written.Gauge is { } gauge)
        {
            _book.SetGauge(gauge);
        }

        if (checkpointChanged)
        {
            CheckpointChanged?.Invoke(cardKey);
        }
    }

    public void OnRestarted(TranscriptSource source, TranscriptRestartReason reason)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (source.IsSubAgent)
        {
            return;
        }

        _book.ForgetGauge(source.SessionId);

        if ((_book.CardForSession(source.SessionId) ?? _cardForSession(source.SessionId)) is { } cardKey)
        {
            CardLineage written = _store.UpdateAsync(cardKey, lineage =>
                lineage.Gauge?.SessionId == source.SessionId ? lineage with { Gauge = null } : lineage,
                CancellationToken.None).GetAwaiter().GetResult();

            _book.Put(cardKey, written);
        }
    }

    private (CardLineage Lineage, bool CheckpointChanged) Apply(
        string cardKey, string sessionId, CardLineage lineage, IReadOnlyList<TranscriptLine> lines)
    {
        SessionGauge gauge = lineage.Gauge is { } kept && string.Equals(kept.SessionId, sessionId, StringComparison.OrdinalIgnoreCase)
            ? kept
            : SessionGauge.Empty(sessionId);
        List<Checkpoint> checkpoints = [.. lineage.Checkpoints];
        bool checkpointChanged = false;

        foreach (TranscriptLine line in lines)
        {
            bool isNew = line.ByteOffset > gauge.LastOffset;

            if (isNew)
            {
                gauge = gauge with
                {
                    Turns = gauge.Turns + (TranscriptReading.IsTurn(line) ? 1 : 0),
                    ContextTokens = TranscriptReading.ContextTokens(line) ?? gauge.ContextTokens,
                    LastLineUuid = line.Uuid ?? gauge.LastLineUuid,
                    LastOffset = line.ByteOffset,
                };
            }

            if (Inherited(lineage, line))
            {
                continue;
            }

            if (line.IsCompactBoundary)
            {
                string id = CheckpointId(line);
                long? post = line.Compaction?.PostTokens;

                if (checkpoints.All(checkpoint => checkpoint.Id != id))
                {
                    DateTimeOffset at = line.TimestampUtc ?? DateTimeOffset.UtcNow;

                    checkpoints.Add(new Checkpoint(id, LineageText.CompactionName(line.Compaction?.Trigger, at), CheckpointKind.Compaction,
                        at, sessionId, line.Uuid, line.ByteOffset, gauge.Turns, post ?? gauge.ContextTokens)
                    {
                        Trigger = line.Compaction?.Trigger,
                        PreTokens = line.Compaction?.PreTokens,
                        PostTokens = post,
                    });
                    checkpointChanged = true;
                }

                if (isNew && post is not null)
                {
                    gauge = gauge with { ContextTokens = post };
                }
            }
            else if (line.IsCompactSummary && SummaryOwner(checkpoints, sessionId, line) is { } index)
            {
                string path = _store.SaveSummaryAsync(cardKey, checkpoints[index].Id, TranscriptReading.SummaryText(line), CancellationToken.None)
                    .GetAwaiter().GetResult();

                checkpoints[index] = checkpoints[index] with { SummaryPath = path };
                checkpointChanged = true;
            }
        }

        return (lineage with { Gauge = gauge, Checkpoints = checkpoints }, checkpointChanged);
    }

    /// <summary>
    /// A fork's transcript begins with its parent's lines. A compaction among them happened to the
    /// parent, before the fork existed, and is not a checkpoint of this card.
    /// </summary>
    private static bool Inherited(CardLineage lineage, TranscriptLine line) =>
        lineage.Origin is { } origin && line.TimestampUtc is { } written && written <= origin.ForkedUtc;

    /// <summary>The latest compaction of this session written before the summary line and still without one.</summary>
    private static int? SummaryOwner(List<Checkpoint> checkpoints, string sessionId, TranscriptLine summary)
    {
        int? found = null;

        for (int index = 0; index < checkpoints.Count; index++)
        {
            Checkpoint checkpoint = checkpoints[index];

            if (checkpoint.Kind == CheckpointKind.Compaction
                && checkpoint.SummaryPath is null
                && string.Equals(checkpoint.SessionId, sessionId, StringComparison.OrdinalIgnoreCase)
                && checkpoint.ByteOffset is { } offset
                && offset < summary.ByteOffset
                && (found is null || offset > checkpoints[found.Value].ByteOffset))
            {
                found = index;
            }
        }

        return found;
    }

    /// <summary>Derived from the boundary line, so reading the same line again names the same checkpoint.</summary>
    public static string CheckpointId(TranscriptLine boundary)
    {
        ArgumentNullException.ThrowIfNull(boundary);

        return Guid.TryParse(boundary.Uuid, out Guid uuid)
            ? $"cp-{uuid:N}"[..15]
            : $"cp-at-{boundary.ByteOffset}";
    }
}
