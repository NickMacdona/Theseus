using Theseus.Core.Mailbox;

namespace Theseus.App.Features.Delivery;

/// <summary>
/// Everything recently sent to one card, of every kind, newest first: what waits, what was handed
/// over and seen, and what expired, was closed or was withdrawn. Reads files; never call on the UI thread.
/// </summary>
internal sealed class DeliveryLedger(ISessionMailbox mailbox)
{
    /// <summary>How many messages a card's list shows, so a busy card's drawer stays light.</summary>
    public const int Limit = 30;

    public Task<IReadOnlyList<DeliveryRow>> ReadAsync(string cardKey, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyList<DeliveryRow>>(() =>
        {
            IEnumerable<DeliveryRow> rows = mailbox.Pending(cardKey).Select(message => DeliveryRow.Pending(message, now))
                .Concat(mailbox.Delivered(cardKey).Select(DeliveryRow.Delivered))
                .Concat(mailbox.Expired(cardKey).Select(record => DeliveryRow.SetAside(record, MessageState.Expired)))
                .Concat(mailbox.Closed(cardKey).Select(record => DeliveryRow.SetAside(record, MessageState.Closed)))
                .Concat(mailbox.Withdrawn(cardKey).Select(DeliveryRow.Withdrawn));

            return [.. rows
                .GroupBy(row => row.Id, StringComparer.Ordinal)
                .Select(group => group.First())
                .OrderByDescending(row => row.CreatedUtc)
                .ThenByDescending(row => row.Id, StringComparer.Ordinal)
                .Take(Limit)];
        }, cancellationToken);

    /// <summary>How many messages wait for the card and can still be handed over.</summary>
    public int Undelivered(string cardKey, DateTimeOffset now) =>
        mailbox.Pending(cardKey).Count(message => message.ExpiresUtc is not { } expires || expires > now);
}
