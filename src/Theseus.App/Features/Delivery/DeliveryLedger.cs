using Theseus.Core.Cards;
using Theseus.Core.Mailbox;

namespace Theseus.App.Features.Delivery;

/// <summary>A mailbox record set aside after its time, with the reason, as the file mailbox keeps it.</summary>
internal delegate IReadOnlyList<(SessionMessage Message, string Reason, DateTimeOffset AtUtc)> SetAsideRecords(string cardKey);

/// <summary>
/// Everything recently sent to one card, of every kind, newest first: what waits, what was handed
/// over and seen, and what expired, was closed or was withdrawn. Reads files; never call on the UI thread.
/// </summary>
internal sealed class DeliveryLedger(
    ISessionMailbox mailbox,
    SetAsideRecords expired,
    SetAsideRecords closed,
    ICardDataStore store)
{
    /// <summary>How many messages a card's list shows, so a busy card's drawer stays light.</summary>
    public const int Limit = 30;

    public const string WithdrawnSection = "delivery-withdrawn";

    public const int WithdrawnKept = 50;

    private readonly SemaphoreSlim _writing = new(1, 1);

    public async Task<IReadOnlyList<DeliveryRow>> ReadAsync(string cardKey, DateTimeOffset now, CancellationToken cancellationToken)
    {
        IReadOnlyList<WithdrawnMessage> withdrawn = await WithdrawnAsync(cardKey, cancellationToken).ConfigureAwait(false);

        return await Task.Run<IReadOnlyList<DeliveryRow>>(() =>
        {
            IEnumerable<DeliveryRow> rows = mailbox.Pending(cardKey).Select(message => DeliveryRow.Pending(message, now))
                .Concat(mailbox.Delivered(cardKey).Select(DeliveryRow.Delivered))
                .Concat(expired(cardKey).Select(record => DeliveryRow.SetAside(record.Message, MessageState.Expired, record.Reason, record.AtUtc)))
                .Concat(closed(cardKey).Select(record => DeliveryRow.SetAside(record.Message, MessageState.Closed, record.Reason, record.AtUtc)))
                .Concat(withdrawn.Select(gone => new DeliveryRow(gone.Id, gone.Kind, gone.FirstLine, MessageState.Withdrawn,
                    $"Withdrawn at {DeliveryRow.Time(gone.WithdrawnUtc)}", gone.CreatedUtc)));

            return [.. rows
                .GroupBy(row => row.Id, StringComparer.Ordinal)
                .Select(group => group.First())
                .OrderByDescending(row => row.CreatedUtc)
                .ThenByDescending(row => row.Id, StringComparer.Ordinal)
                .Take(Limit)];
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>How many messages wait for the card and can still be handed over.</summary>
    public int Undelivered(string cardKey, DateTimeOffset now) =>
        mailbox.Pending(cardKey).Count(message => message.ExpiresUtc is not { } expires || expires > now);

    public async Task<IReadOnlyList<WithdrawnMessage>> WithdrawnAsync(string cardKey, CancellationToken cancellationToken) =>
        await store.ReadAsync<List<WithdrawnMessage>>(cardKey, WithdrawnSection, cancellationToken).ConfigureAwait(false) ?? [];

    public async Task RecordWithdrawnAsync(string cardKey, WithdrawnMessage message, CancellationToken cancellationToken)
    {
        await _writing.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            IReadOnlyList<WithdrawnMessage> kept = await WithdrawnAsync(cardKey, cancellationToken).ConfigureAwait(false);
            List<WithdrawnMessage> next = [.. kept.Prepend(message).Take(WithdrawnKept)];

            await store.WriteAsync(cardKey, WithdrawnSection, next, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writing.Release();
        }
    }
}
