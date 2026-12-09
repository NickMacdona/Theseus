using Theseus.App.Services;
using Theseus.Core.Diagnostics;
using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;

namespace Theseus.App.Features.Delivery;

internal sealed record DeliverNowDecision(bool CanDeliver, string Reason)
{
    /// <summary>
    /// Only an idle session is woken. Typing lands as input, so a session waiting on its owner would
    /// take the keystroke as the answer to its question.
    /// </summary>
    public static DeliverNowDecision For(LiveSession? session)
    {
        if (session is null)
        {
            return new DeliverNowDecision(false, "No live session: queued messages are handed over when a session starts on this card.");
        }

        if (string.Equals(session.Status, "waiting", StringComparison.OrdinalIgnoreCase))
        {
            return new DeliverNowDecision(false, "The session is waiting on the owner; typing into it would answer its question.");
        }

        if (string.Equals(session.Status, "idle", StringComparison.OrdinalIgnoreCase))
        {
            return new DeliverNowDecision(true, "Wakes the idle session; its hook then hands over what is queued.");
        }

        return new DeliverNowDecision(false, "The session is working; it takes queued messages at its next hook event that allows them.");
    }
}

/// <summary>What the owner can do to a queued message from the delivery view.</summary>
internal interface IDeliveryActions
{
    DeliverNowDecision Decide(string cardKey);

    /// <summary>Wakes the card's idle session so its hook hands over what is queued. Call on the UI thread.</summary>
    /// <returns>What happened, to show the owner.</returns>
    Task<string> DeliverNowAsync(string cardKey, CancellationToken cancellationToken);

    /// <summary>Takes back a message nobody has claimed yet.</summary>
    /// <returns>False when it had already been claimed or was gone.</returns>
    Task<bool> WithdrawAsync(string cardKey, DeliveryRow row, CancellationToken cancellationToken);
}

/// <param name="nudge">Types the content-free marker into the session's tab; cannot be exercised unattended.</param>
internal sealed class DeliveryActions(
    ISessionMailbox mailbox,
    DeliveryLedger ledger,
    WakeAttempts attempts,
    Func<LiveSession, NudgeOutcome> nudge,
    Func<DateTimeOffset> now) : IDeliveryActions
{
    private volatile IReadOnlyDictionary<string, LiveSession> _sessions =
        new Dictionary<string, LiveSession>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Takes the cards' live sessions from the latest refresh.</summary>
    public void Observe(BoardSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        Dictionary<string, LiveSession> sessions = new(StringComparer.OrdinalIgnoreCase);

        foreach (Workstream card in snapshot.Cards)
        {
            if (card.LastSessionId is { } sessionId
                && snapshot.Sessions.FirstOrDefault(live => string.Equals(live.SessionId, sessionId, StringComparison.OrdinalIgnoreCase))
                    is { } session)
            {
                sessions[card.Key] = session;
            }
        }

        _sessions = sessions;
    }

    public DeliverNowDecision Decide(string cardKey) =>
        DeliverNowDecision.For(_sessions.GetValueOrDefault(cardKey));

    public async Task<string> DeliverNowAsync(string cardKey, CancellationToken cancellationToken)
    {
        LiveSession? session = _sessions.GetValueOrDefault(cardKey);
        DeliverNowDecision decision = DeliverNowDecision.For(session);

        if (!decision.CanDeliver || session is null)
        {
            return decision.Reason;
        }

        // Resumes on the caller's thread: the keystroke has to be sent from the UI thread.
        IReadOnlyList<SessionMessage> pending = await Task.Run(() => mailbox.Pending(cardKey), cancellationToken);

        foreach (SessionMessage message in pending)
        {
            attempts.Record(message.Id);
        }

        NudgeOutcome outcome = nudge(session);
        TheseusLog.Information("The owner asked to deliver now to {Card}: {Outcome}", cardKey, outcome);

        return outcome == NudgeOutcome.Sent
            ? "Woke the session; its hook hands over what is queued."
            : $"The session could not be woken ({outcome}); the messages stay queued for its next turn.";
    }

    public async Task<bool> WithdrawAsync(string cardKey, DeliveryRow row, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);

        bool withdrawn = await Task.Run(() => mailbox.Withdraw(row.Id), cancellationToken).ConfigureAwait(false);

        if (withdrawn)
        {
            await ledger.RecordWithdrawnAsync(cardKey,
                new WithdrawnMessage(row.Id, row.Kind, row.FirstLine, row.CreatedUtc, now()), cancellationToken).ConfigureAwait(false);
        }

        return withdrawn;
    }
}
