using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Stopping;

namespace Theseus.Core.Lineage;

/// <summary>What an owner's action on a card came to: what was done, or the reason nothing was.</summary>
public sealed record LineageOutcome(bool Done, string Text)
{
    public static LineageOutcome Ok(string text) => new(true, text);

    public static LineageOutcome Refused(string reason) => new(false, reason);
}

/// <summary>
/// The single surface for checkpoints and what follows from them: recording one by hand, asking a
/// card's session for a tidy, and telling a card's forks what their parent has checkpointed since
/// they were made. Everything a session is told here goes through the mailbox.
/// </summary>
public sealed class LineageService
{
    /// <summary>
    /// How long a compaction's forks wait for its summary to be saved before they are told without
    /// one. The summary line follows the boundary line at once, so this only matters when it never comes.
    /// </summary>
    public static readonly TimeSpan SummaryGrace = TimeSpan.FromMinutes(1);

    private readonly LineageStore _store;
    private readonly LineageBook _book;
    private readonly ISessionMailbox _mailbox;
    private readonly MessageKinds _kinds;
    private readonly LineageSettings _settings;
    private readonly Func<DateTimeOffset> _now;
    private readonly Func<Workstream, string?> _handover;

    /// <param name="handover">The card's handover document if it has one on disk, or null. Called off the UI thread.</param>
    public LineageService(
        LineageStore store,
        LineageBook book,
        ISessionMailbox mailbox,
        MessageKinds kinds,
        LineageSettings settings,
        Func<DateTimeOffset> now,
        Func<Workstream, string?>? handover = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(mailbox);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(now);

        _store = store;
        _book = book;
        _mailbox = mailbox;
        _kinds = kinds;
        _settings = settings;
        _now = now;
        _handover = handover ?? ExistingHandover;
    }

    public LineageSettings Settings => _settings;

    /// <summary>Records the current moment of the card's session under the owner's name for it. Nothing is sent to the session.</summary>
    public async Task<LineageOutcome> RecordCheckpointAsync(string cardKey, string? name, CancellationToken cancellationToken)
    {
        string wanted = LineageText.Short(name);

        if (wanted.Length == 0)
        {
            return LineageOutcome.Refused("A checkpoint needs a name.");
        }

        if (_book.Card(cardKey) is not { LastSessionId: { Length: > 0 } sessionId })
        {
            return LineageOutcome.Refused("This card has no session to record a checkpoint of.");
        }

        SessionGauge gauge = _book.Gauge(sessionId) ?? SessionGauge.Empty(sessionId);
        Checkpoint checkpoint = new($"cp-{Guid.NewGuid():N}"[..15], wanted, CheckpointKind.Owner, _now(), sessionId,
            gauge.LastLineUuid, gauge.LastOffset < 0 ? null : gauge.LastOffset, gauge.Turns, gauge.ContextTokens);

        CardLineage written = await _store.UpdateAsync(cardKey,
            lineage => lineage with { Checkpoints = [.. lineage.Checkpoints, checkpoint] }, cancellationToken).ConfigureAwait(false);

        _book.Put(cardKey, written);

        return LineageOutcome.Ok($"Recorded checkpoint \"{wanted}\" at {LineageText.Turns(gauge.Turns)}.");
    }

    /// <summary>
    /// Sends the card's session one message saying the owner asked for a tidy, with the guide's path
    /// when the settings name one. The board types nothing and compacts nothing; when the session's
    /// conversation is compacted the observer records the checkpoint.
    /// </summary>
    public async Task<LineageOutcome> AskForTidyAsync(string cardKey, CancellationToken cancellationToken)
    {
        if (_book.Card(cardKey) is not { LastSessionId: { Length: > 0 } sessionId })
        {
            return LineageOutcome.Refused("This card has no session to ask.");
        }

        SessionMessage message = _kinds.Create(cardKey, sessionId, LineageText.TidyKind,
            LineageText.TidyRequest(_settings.TidyGuide), _now());

        await _mailbox.EnqueueAsync(message, cancellationToken).ConfigureAwait(false);

        return LineageOutcome.Ok("Asked. The message reaches the session on its next hook event.");
    }

    /// <summary>
    /// Tells every fork what its own parent has checkpointed since the fork was made: one message per
    /// fork per checkpoint, however often this runs and across a restart. A fork of a fork hears of
    /// its own parent's checkpoints only.
    /// </summary>
    /// <returns>How many messages were sent.</returns>
    public async Task<int> TellForksOfNewCheckpointsAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = _now();
        int sent = 0;

        foreach (KeyValuePair<string, CardLineage> parent in _book.Lineages)
        {
            foreach (Checkpoint checkpoint in parent.Value.Checkpoints.OrderBy(checkpoint => checkpoint.AtUtc))
            {
                if (checkpoint is { Kind: CheckpointKind.Compaction, SummaryPath: null } && now - checkpoint.AtUtc < SummaryGrace)
                {
                    continue;
                }

                sent += await TellAsync(parent.Key, parent.Value, checkpoint, again: false, cancellationToken).ConfigureAwait(false);
            }
        }

        return sent;
    }

    /// <summary>The owner's own "Tell forks": sends the chosen checkpoint to every fork made before it, told already or not.</summary>
    public async Task<LineageOutcome> TellForksAsync(string parentKey, string checkpointId, CancellationToken cancellationToken)
    {
        CardLineage parent = await _store.ReadAsync(parentKey, cancellationToken).ConfigureAwait(false);

        if (parent.Checkpoints.FirstOrDefault(candidate => candidate.Id == checkpointId) is not { } checkpoint)
        {
            return LineageOutcome.Refused("That checkpoint is no longer recorded on this card.");
        }

        int sent = await TellAsync(parentKey, parent, checkpoint, again: true, cancellationToken).ConfigureAwait(false);

        return sent == 0
            ? LineageOutcome.Refused("No fork of this card was made before that checkpoint.")
            : LineageOutcome.Ok($"Told {(sent == 1 ? "1 fork" : $"{sent} forks")}.");
    }

    private async Task<int> TellAsync(string parentKey, CardLineage parent, Checkpoint checkpoint, bool again, CancellationToken cancellationToken)
    {
        int sent = 0;
        string? pointerLabel = null;
        string? pointerPath = null;
        bool pointerRead = false;

        foreach (ForkChild child in parent.Children)
        {
            if (_book.Card(child.Key) is null)
            {
                continue;
            }

            CardLineage lineage = _book.Lineage(child.Key);

            if (lineage.Origin is not { } origin
                || !string.Equals(origin.ParentKey, parentKey, StringComparison.OrdinalIgnoreCase)
                || origin.State is ForkState.Failed or ForkState.Pending
                || origin.ForkedUtc >= checkpoint.AtUtc
                || (!again && origin.ToldCheckpointIds.Contains(checkpoint.Id)))
            {
                continue;
            }

            // A message enqueued just before a crash was never written down as told; the mailbox still has it.
            if (again || !AlreadyInMailbox(child.Key, checkpoint.Id))
            {
                if (!pointerRead)
                {
                    (pointerLabel, pointerPath) = Pointer(parentKey, checkpoint);
                    pointerRead = true;
                }

                string title = _book.Card(parentKey)?.Title ?? parent.Title ?? origin.ParentTitle;
                string text = LineageText.SinceYouForked(title, parentKey, checkpoint,
                    Math.Max(0, checkpoint.Turns - origin.ParentTurnsAtFork), pointerLabel, pointerPath);
                SessionMessage message = _kinds.Create(child.Key, null, LineageText.SinceForkKind, text, _now()) with
                {
                    Attributes = new Dictionary<string, string> { [LineageText.CheckpointAttribute] = checkpoint.Id },
                };

                await _mailbox.EnqueueAsync(message, cancellationToken).ConfigureAwait(false);
                sent++;
            }

            CardLineage written = await _store.UpdateAsync(child.Key, current => current.Origin is { } known
                    && !known.ToldCheckpointIds.Contains(checkpoint.Id)
                    ? current with { Origin = known with { ToldCheckpointIds = [.. known.ToldCheckpointIds, checkpoint.Id] } }
                    : current,
                cancellationToken).ConfigureAwait(false);

            _book.Put(child.Key, written);
        }

        return sent;
    }

    private bool AlreadyInMailbox(string childKey, string checkpointId) =>
        _mailbox.Pending(childKey).Concat(_mailbox.Delivered(childKey).Select(receipt => receipt.Message))
            .Any(message => message.Kind == LineageText.SinceForkKind
                            && message.Attributes.TryGetValue(LineageText.CheckpointAttribute, out string? told)
                            && told == checkpointId);

    private (string? Label, string? Path) Pointer(string parentKey, Checkpoint checkpoint)
    {
        if (checkpoint.SummaryPath is { } summary)
        {
            return ("Summary", summary);
        }

        return _book.Card(parentKey) is { } parent && _handover(parent) is { } handover
            ? ("Handover", handover)
            : (null, null);
    }

    private static string? ExistingHandover(Workstream card)
    {
        string? path = string.IsNullOrWhiteSpace(card.StatusDocumentPath) ? HandoffPath.Discover(card) : card.StatusDocumentPath;

        return path is not null && File.Exists(path) ? path : null;
    }
}
