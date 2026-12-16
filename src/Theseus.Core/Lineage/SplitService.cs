using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Notes;
using Theseus.Core.Sessions;

namespace Theseus.Core.Lineage;

/// <summary>One child the owner asked for.</summary>
public sealed record SplitChild(string Title, string Role);

/// <summary>What became of one child of a split.</summary>
/// <param name="CardKey">The card made for it, or null when it was refused before a card was made.</param>
public sealed record SplitChildOutcome(string Title, string? CardKey, ForkState State, string? SessionId, string? Detail)
{
    public string Describe() => State switch
    {
        ForkState.Started => $"{Title}: started as a fork, session {SessionId}.",
        ForkState.Mismatch => $"{Title}: started, but not as asked. {Detail}",
        ForkState.Unconfirmed => $"{Title}: {Detail}",
        ForkState.Failed => $"{Title}: failed. {Detail}",
        _ => $"{Title}: waiting to start.",
    };
}

public sealed record SplitOutcome(string? Refusal, IReadOnlyList<SplitChildOutcome> Children)
{
    public bool Refused => Refusal is not null;
}

/// <summary>What the split form says about a card before anything is started. Facts only.</summary>
/// <param name="Refusal">Why this card cannot be split, or null.</param>
/// <param name="Notes">Facts the owner should have in front of them when starting.</param>
public sealed record SplitReadiness(string? Refusal, IReadOnlyList<string> Notes)
{
    public bool CanSplit => Refusal is null;
}

/// <summary>
/// Splits a card: makes a card per child, records where each came from, and starts each as a fork of
/// the parent's current session, one after another. A fork takes the parent as it is at that moment;
/// a checkpoint is only named in the record, never gone back to.
/// </summary>
public sealed class SplitService
{
    public const string WorkingNote =
        "This card's session is working. Each fork inherits the turn as it stands, unfinished.";

    public const string NoLiveSessionNote =
        "This card's session is not running. Its transcript is on disk, which is all a fork needs.";

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(200);

    private readonly ISplitHost _host;
    private readonly LineageStore _store;
    private readonly LineageBook _book;
    private readonly SessionsSeen _seen;
    private readonly Func<string, bool> _transcriptExists;
    private readonly Func<DateTimeOffset> _now;
    private readonly TimeSpan _startTimeout;

    /// <param name="transcriptExists">Whether a session's transcript is on disk. Called off the UI thread.</param>
    public SplitService(
        ISplitHost host,
        LineageStore store,
        LineageBook book,
        SessionsSeen seen,
        Func<string, bool> transcriptExists,
        Func<DateTimeOffset> now,
        TimeSpan startTimeout)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(seen);
        ArgumentNullException.ThrowIfNull(transcriptExists);
        ArgumentNullException.ThrowIfNull(now);

        _host = host;
        _store = store;
        _book = book;
        _seen = seen;
        _transcriptExists = transcriptExists;
        _now = now;
        _startTimeout = startTimeout;
    }

    /// <summary>Whether the card can be split now, and what the owner is told beside the form.</summary>
    public Task<SplitReadiness> ReadinessAsync(string parentKey, IReadOnlyList<LiveSession> live, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            if (_book.Card(parentKey) is not { } parent)
            {
                return new SplitReadiness("This card is not on the board.", []);
            }

            if (string.IsNullOrWhiteSpace(parent.LastSessionId))
            {
                return new SplitReadiness("This card has never had a session, so there is no conversation to fork.", []);
            }

            if (!_transcriptExists(parent.LastSessionId))
            {
                return new SplitReadiness(
                    $"The transcript of this card's session {parent.LastSessionId} is not on disk, so it cannot be forked.", []);
            }

            if (_host.Impediment is { } impediment)
            {
                return new SplitReadiness(impediment, []);
            }

            List<string> notes = [];
            CardSessionState state = NoteCard.From(parent, live).Session;

            if (state == CardSessionState.Working)
            {
                notes.Add(WorkingNote);
            }
            else if (state == CardSessionState.None)
            {
                notes.Add(NoLiveSessionNote);
            }

            CardLineage lineage = _book.Lineage(parentKey);
            SessionGauge? gauge = _book.Gauge(parent.LastSessionId);

            notes.Add(lineage.LatestCheckpoint is { } checkpoint
                ? $"Latest checkpoint: \"{checkpoint.Name}\", {LineageText.Turns(Math.Max(0, (gauge?.Turns ?? checkpoint.Turns) - checkpoint.Turns))} ago. Forks take the session as it is now, not as it was then."
                : "No checkpoint is recorded on this card. Forks take the session as it is now.");

            return new SplitReadiness(null, notes);
        }, cancellationToken);

    /// <summary>
    /// Makes and starts every child, in order. A child that fails keeps its card, marked with the
    /// reason, and the rest still start. <paramref name="progress"/> hears of each child as it settles.
    /// </summary>
    public async Task<SplitOutcome> SplitAsync(
        string parentKey,
        IReadOnlyList<SplitChild> children,
        IProgress<SplitChildOutcome>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(children);

        if (children.Count == 0)
        {
            return new SplitOutcome("A split needs at least one child.", []);
        }

        if (children.Any(child => string.IsNullOrWhiteSpace(child.Title) || string.IsNullOrWhiteSpace(child.Role)))
        {
            return new SplitOutcome("Every child needs a title and a role line.", []);
        }

        SplitReadiness readiness = await ReadinessAsync(parentKey, [], cancellationToken).ConfigureAwait(false);

        if (readiness.Refusal is { } refusal)
        {
            return new SplitOutcome(refusal, []);
        }

        Workstream parent = _book.Card(parentKey)!;
        string parentSessionId = parent.LastSessionId!;
        List<SplitChildOutcome> outcomes = [];

        foreach (SplitChild child in children)
        {
            SplitChildOutcome outcome = await ForkAsync(parent, parentSessionId, child, cancellationToken).ConfigureAwait(false);

            outcomes.Add(outcome);
            progress?.Report(outcome);
        }

        return new SplitOutcome(null, outcomes);
    }

    /// <summary>
    /// Starts a card that already exists as a fork of another card's current session, under the same
    /// conditions and with the same record as a child of a split. The fork opens with
    /// <paramref name="opening"/> exactly as given. The card's working directory has to be the parent's.
    /// </summary>
    /// <returns>What became of the fork. A card the parent cannot be forked for is left without a lineage record.</returns>
    public async Task<SplitChildOutcome> ForkCardAsync(string parentKey, Workstream card, string opening, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentException.ThrowIfNullOrWhiteSpace(opening);

        SplitReadiness readiness = await ReadinessAsync(parentKey, [], cancellationToken).ConfigureAwait(false);

        if (readiness.Refusal is { } refusal)
        {
            return new SplitChildOutcome(card.Title, card.Key, ForkState.Failed, null, refusal);
        }

        Workstream parent = _book.Card(parentKey)!;

        return await StartAsync(parent, parent.LastSessionId!, card, opening, _ => opening, cancellationToken).ConfigureAwait(false);
    }

    private async Task<SplitChildOutcome> ForkAsync(Workstream parent, string parentSessionId, SplitChild asked, CancellationToken cancellationToken)
    {
        string title = LineageText.Short(asked.Title, 120);
        Workstream card;

        try
        {
            card = await _host.CreateCardAsync(new ForkCardRequest(parent, title, asked.Role.Trim()), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return new SplitChildOutcome(title, null, ForkState.Failed, null, $"Its card could not be made: {exception.Message}");
        }

        return await StartAsync(parent, parentSessionId, card, asked.Role.Trim(),
            forkedUtc => LineageText.ForkOpening(card.Title, card.Key, parent.Title, parent.Key, forkedUtc, asked.Role), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Records where the card came from and starts it as a fork, opening with what <paramref name="opening"/> gives.</summary>
    private async Task<SplitChildOutcome> StartAsync(
        Workstream parent,
        string parentSessionId,
        Workstream card,
        string role,
        Func<DateTimeOffset, string> opening,
        CancellationToken cancellationToken)
    {
        DateTimeOffset forkedUtc = _now();
        CardLineage parentLineage = _book.Lineage(parent.Key);
        Checkpoint? checkpoint = parentLineage.LatestCheckpoint;
        int parentTurns = _book.Gauge(parentSessionId)?.Turns ?? checkpoint?.Turns ?? 0;

        ForkOrigin origin = new(parent.Key, parent.Title, parentSessionId, checkpoint?.Id, checkpoint?.Name, forkedUtc, parentTurns,
            checkpoint is null ? null : Math.Max(0, parentTurns - checkpoint.Turns), role, LineageText.RoleName(card.Title));

        _book.ExpectFork(card.Key, opening(forkedUtc));

        try
        {
            await WriteOriginAsync(card, origin, cancellationToken).ConfigureAwait(false);

            CardLineage parentWritten = await _store.UpdateAsync(parent.Key, lineage => lineage with
            {
                Title = parent.Title,
                Children = [.. lineage.Children.Where(known => !string.Equals(known.Key, card.Key, StringComparison.OrdinalIgnoreCase)),
                    new ForkChild(card.Key, card.Title, forkedUtc)],
            }, cancellationToken).ConfigureAwait(false);

            _book.Put(parent.Key, parentWritten);

            ForkStart start = await _host.StartForkAsync(card, parentSessionId, cancellationToken).ConfigureAwait(false);

            origin = start.Refusal is { } refused
                ? origin with { State = ForkState.Failed, Detail = refused }
                : await SettleAsync(origin with { MintedSessionId = start.SessionId, LaunchId = start.LaunchId }, start, cancellationToken)
                    .ConfigureAwait(false);
        }
        finally
        {
            _book.ForkLaunched(card.Key);
        }

        await WriteOriginAsync(card, origin, cancellationToken).ConfigureAwait(false);

        return new SplitChildOutcome(card.Title, card.Key, origin.State, origin.SeenSessionId ?? origin.MintedSessionId, origin.Detail);
    }

    /// <summary>Waits for the fork's session start receipt, a known failure, or the time allowed, whichever is first.</summary>
    private async Task<ForkOrigin> SettleAsync(ForkOrigin origin, ForkStart start, CancellationToken cancellationToken)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow + _startTimeout;

        while (true)
        {
            if (_seen.Find(start.LaunchId) is { } receipt)
            {
                return string.Equals(receipt.SessionId, start.SessionId, StringComparison.OrdinalIgnoreCase)
                    ? origin with { State = ForkState.Started, SeenSessionId = receipt.SessionId }
                    : origin with
                    {
                        State = ForkState.Mismatch,
                        SeenSessionId = receipt.SessionId,
                        Detail = $"The board chose session {start.SessionId} for this fork; the session that started reports {receipt.SessionId}.",
                    };
            }

            if (await _host.FailureOfAsync(start, cancellationToken).ConfigureAwait(false) is { } failure)
            {
                return origin with { State = ForkState.Failed, Detail = failure };
            }

            if (DateTimeOffset.UtcNow >= deadline)
            {
                return origin with
                {
                    State = ForkState.Unconfirmed,
                    Detail = $"Its tab was started, and no session start was seen in {_startTimeout.TotalSeconds:0} s.",
                };
            }

            await Task.Delay(Poll, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task WriteOriginAsync(Workstream card, ForkOrigin origin, CancellationToken cancellationToken)
    {
        CardLineage written = await _store.UpdateAsync(card.Key,
            lineage => lineage with { Title = card.Title, Origin = origin with { ToldCheckpointIds = lineage.Origin?.ToldCheckpointIds ?? [] } },
            cancellationToken).ConfigureAwait(false);

        _book.Put(card.Key, written);
    }
}
