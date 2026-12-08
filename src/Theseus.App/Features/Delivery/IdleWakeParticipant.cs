using Theseus.App.Services;
using Theseus.Core.Diagnostics;
using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;

namespace Theseus.App.Features.Delivery;

/// <summary>
/// Starts a turn in an idle session that has an interrupt waiting, by typing a marker into its tab;
/// the hook then delivers the message. Each message is tried once: a keystroke that did not land is
/// reported and left for the user, never retried on every refresh.
/// </summary>
/// <param name="sinceUserInput">How long since the user last typed or clicked anywhere.</param>
/// <param name="nudge">Types the marker into the session's tab and says what happened.</param>
internal sealed class IdleWakeParticipant(
    ISessionMailbox mailbox,
    Func<TimeSpan> sinceUserInput,
    Func<LiveSession, NudgeOutcome> nudge,
    TimeSpan userQuiet) : IRefreshParticipant
{
    private readonly HashSet<string> _attempted = new(StringComparer.Ordinal);

    public string Name => "idle wake";

    public TimeSpan MinimumInterval => TimeSpan.Zero;

    public Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        IReadOnlyList<IdleWakeCandidate> due = Due(snapshot);

        return Task.FromResult<Action<IBoardSurface>>(surface => Wake(due, surface));
    }

    /// <summary>The sessions to wake now, each with the untried interrupts waiting for it.</summary>
    public IReadOnlyList<IdleWakeCandidate> Due(BoardSnapshot snapshot)
    {
        List<IdleWakeCandidate> due = [];

        foreach (Workstream card in snapshot.Cards)
        {
            if (card.LastSessionId is not { } sessionId
                || snapshot.Sessions.FirstOrDefault(live => string.Equals(live.SessionId, sessionId, StringComparison.OrdinalIgnoreCase))
                    is not { } session)
            {
                continue;
            }

            // A stop is left out: stopping routes and nudges its own request.
            IReadOnlyList<SessionMessage> waiting = [.. mailbox.Pending(card.Key).Where(message =>
                message.Urgency == MessageUrgency.Interrupt
                && message.Kind != MessageKinds.Stop
                && (message.SessionId is null || string.Equals(message.SessionId, sessionId, StringComparison.OrdinalIgnoreCase))
                && (message.ExpiresUtc is not { } expires || expires > snapshot.NowUtc)
                && !Attempted(message.Id))];

            if (waiting.Count == 0)
            {
                continue;
            }

            TimeSpan? idleFor = session.StatusSinceUtc is { } since ? snapshot.NowUtc - since : null;
            IdleWakeDecision decision = IdleWakePolicy.Decide(
                MessageUrgency.Interrupt, session.Status, idleFor, sinceUserInput(), userQuiet);

            if (decision.Wake)
            {
                due.Add(new IdleWakeCandidate(card.Key, session, waiting));
            }
        }

        return due;
    }

    /// <summary>Types into each session once. Call on the UI thread.</summary>
    public void Wake(IReadOnlyList<IdleWakeCandidate> due, IBoardSurface surface)
    {
        foreach (IdleWakeCandidate candidate in due)
        {
            List<string> untried = [];

            lock (_attempted)
            {
                untried.AddRange(candidate.Messages.Select(message => message.Id).Where(_attempted.Add));
            }

            if (untried.Count == 0)
            {
                continue;
            }

            NudgeOutcome outcome = nudge(candidate.Session);

            TheseusLog.Information(
                "Woke the idle session of {Card} for {Count} waiting interrupt(s): {Outcome}",
                candidate.CardKey, untried.Count, outcome);

            if (outcome != NudgeOutcome.Sent)
            {
                surface.Notice(
                    $"{candidate.CardKey} has an urgent message waiting and its idle session could not be woken ({outcome}). It will be delivered on the session's next turn.");
            }
        }
    }

    private bool Attempted(string messageId)
    {
        lock (_attempted)
        {
            return _attempted.Contains(messageId);
        }
    }
}

internal sealed record IdleWakeCandidate(string CardKey, LiveSession Session, IReadOnlyList<SessionMessage> Messages);
