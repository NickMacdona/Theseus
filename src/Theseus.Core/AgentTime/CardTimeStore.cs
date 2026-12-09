using System.Collections.Concurrent;
using Theseus.Core.Cards;

namespace Theseus.Core.AgentTime;

/// <summary>The ticket a card's time belongs to from <paramref name="AtUtc"/> on; null is "no ticket".</summary>
public sealed record TicketChange(DateTimeOffset AtUtc, string? Ticket, bool SetByOwner);

/// <summary>What the owner decides about a card's time, as kept in its <c>time</c> section.</summary>
/// <param name="OwnerTicket">The ticket the owner chose for time, or null to follow the card's first issue key.</param>
/// <param name="TicketHistory">Oldest first. Time before the first entry belongs to the first entry's ticket.</param>
public sealed record CardTimeData(double? EstimateHours, string? OwnerTicket, IReadOnlyList<TicketChange> TicketHistory)
{
    public static CardTimeData Empty { get; } = new(null, null, []);

    public string? CurrentTicket => TicketHistory.Count == 0 ? null : TicketHistory[^1].Ticket;

    /// <summary>The ticket time at this moment belongs to.</summary>
    public string? TicketAt(DateTimeOffset at)
    {
        string? ticket = TicketHistory.Count == 0 ? null : TicketHistory[0].Ticket;

        foreach (TicketChange change in TicketHistory)
        {
            if (change.AtUtc > at)
            {
                break;
            }

            ticket = change.Ticket;
        }

        return ticket;
    }
}

/// <summary>
/// The one writer of a card's <c>time</c> section. Each change is a read-modify-write under a gate
/// per card, so the owner's edit and the board noticing a changed issue key cannot lose each other.
/// </summary>
public sealed class CardTimeStore(ICardDataStore store)
{
    public const string Section = "time";

    private readonly ConcurrentDictionary<string, CardTimeData> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.OrdinalIgnoreCase);

    public async Task<CardTimeData> ReadAsync(string cardKey, CancellationToken cancellationToken)
    {
        if (_known.TryGetValue(cardKey, out CardTimeData? known))
        {
            return known;
        }

        return await ChangeAsync(cardKey, data => data, cancellationToken).ConfigureAwait(false);
    }

    /// <exception cref="ArgumentOutOfRangeException">The estimate is negative or not a number.</exception>
    public Task<CardTimeData> SetEstimateAsync(string cardKey, double? hours, CancellationToken cancellationToken)
    {
        if (hours is { } value && (!double.IsFinite(value) || value < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(hours), hours, "An estimate is a number of hours, zero or more.");
        }

        return ChangeAsync(cardKey, data => data with { EstimateHours = hours }, cancellationToken);
    }

    /// <summary>
    /// Sets the ticket the owner wants this card's time on, or with null goes back to following the
    /// card's first issue key. The change applies from <paramref name="nowUtc"/>; earlier time stays where it was.
    /// </summary>
    public Task<CardTimeData> SetOwnerTicketAsync(
        string cardKey, string? ticket, string? cardFirstIssueKey, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        string? chosen = Clean(ticket);

        return ChangeAsync(cardKey,
            data => WithTicket(data with { OwnerTicket = chosen }, chosen ?? Clean(cardFirstIssueKey), chosen is not null, nowUtc),
            cancellationToken);
    }

    /// <summary>Records the card's first issue key as its ticket from now on, when the owner has not chosen one and it differs.</summary>
    public async Task<CardTimeData> ObserveCardAsync(
        string cardKey, string? cardFirstIssueKey, DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        string? first = Clean(cardFirstIssueKey);

        if (_known.TryGetValue(cardKey, out CardTimeData? known)
            && known.TicketHistory.Count > 0
            && (known.OwnerTicket is not null || Same(known.CurrentTicket, first)))
        {
            return known;
        }

        return await ChangeAsync(cardKey,
            data => data.OwnerTicket is null ? WithTicket(data, first, false, nowUtc) : data,
            cancellationToken).ConfigureAwait(false);
    }

    private static CardTimeData WithTicket(CardTimeData data, string? ticket, bool byOwner, DateTimeOffset nowUtc) =>
        data.TicketHistory.Count > 0 && Same(data.CurrentTicket, ticket)
            ? data
            : data with { TicketHistory = [.. data.TicketHistory, new TicketChange(nowUtc, ticket, byOwner)] };

    private async Task<CardTimeData> ChangeAsync(
        string cardKey, Func<CardTimeData, CardTimeData> change, CancellationToken cancellationToken)
    {
        SemaphoreSlim gate = _gates.GetOrAdd(cardKey, _ => new SemaphoreSlim(1, 1));

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (!_known.TryGetValue(cardKey, out CardTimeData? current))
            {
                current = await store.ReadAsync<CardTimeData>(cardKey, Section, cancellationToken).ConfigureAwait(false)
                          ?? CardTimeData.Empty;
                current = current.TicketHistory is null ? current with { TicketHistory = [] } : current;
            }

            CardTimeData changed = change(current);

            if (!ReferenceEquals(changed, current))
            {
                await store.WriteAsync(cardKey, Section, changed, cancellationToken).ConfigureAwait(false);
            }

            _known[cardKey] = changed;

            return changed;
        }
        finally
        {
            gate.Release();
        }
    }

    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string? Clean(string? ticket) => string.IsNullOrWhiteSpace(ticket) ? null : ticket.Trim();
}
