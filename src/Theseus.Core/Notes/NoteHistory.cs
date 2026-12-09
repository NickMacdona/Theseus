using Theseus.Core.Cards;
using Theseus.Core.Mailbox;

namespace Theseus.Core.Notes;

public enum NoteDeliveryState
{
    Queued,
    Handed,
    Seen,
    Gone,
}

/// <param name="HookEvent">The hook event that handed it over, once it has been.</param>
/// <param name="AtUtc">When it was handed over, or when it was seen in the transcript.</param>
public sealed record NoteDelivery(NoteDeliveryState State, string? HookEvent, DateTimeOffset? AtUtc)
{
    public static readonly NoteDelivery Queued = new(NoteDeliveryState.Queued, null, null);

    public static readonly NoteDelivery Gone = new(NoteDeliveryState.Gone, null, null);

    public string Describe() => State switch
    {
        NoteDeliveryState.Queued => "queued",
        NoteDeliveryState.Handed => $"handed to the session ({HookEvent}, {AtUtc:u})",
        NoteDeliveryState.Seen => $"seen in the transcript ({AtUtc:u})",
        _ => "no longer in the mailbox: expired, withdrawn or closed",
    };

    public string Word() => State switch
    {
        NoteDeliveryState.Queued => "queued",
        NoteDeliveryState.Handed => "handed",
        NoteDeliveryState.Seen => "seen",
        _ => "gone",
    };
}

/// <param name="Sent">True for a note this card sent, false for one it received.</param>
/// <param name="CounterpartKey">The other card, or null for a note from the owner.</param>
public sealed record NoteEntry(
    string MessageId,
    bool Sent,
    string? CounterpartKey,
    string Text,
    DateTimeOffset AtUtc,
    NoteDelivery Delivery);

/// <summary>The notes a card has sent and received, read from its log, each with where it has got to in the mailbox.</summary>
public sealed class NoteHistory(ICardLog log, ISessionMailbox mailbox)
{
    /// <summary>Newest first, at most <paramref name="limit"/>.</summary>
    public async Task<IReadOnlyList<NoteEntry>> ReadAsync(
        string cardKey, DateTimeOffset? since, int limit, CancellationToken cancellationToken)
    {
        List<CardLogEntry> notes = [];

        await foreach (CardLogEntry entry in log.ReadAsync(cardKey, cancellationToken).ConfigureAwait(false))
        {
            if (entry.Kind is NoteMessages.SentLogKind or NoteMessages.ReceivedLogKind
                && entry.Reference is not null
                && (since is not { } after || entry.AtUtc >= after))
            {
                notes.Add(entry);
            }
        }

        List<CardLogEntry> newest = [.. notes.OrderByDescending(entry => entry.AtUtc).Take(limit)];

        return await Task.Run<IReadOnlyList<NoteEntry>>(() =>
        {
            Dictionary<string, Func<string, NoteDelivery>> byCard = new(StringComparer.OrdinalIgnoreCase);

            return [.. newest.Select(entry =>
            {
                bool sent = entry.Kind == NoteMessages.SentLogKind;
                string recipient = sent ? entry.RelatedCardKey ?? string.Empty : cardKey;

                if (!byCard.TryGetValue(recipient, out Func<string, NoteDelivery>? lookup))
                {
                    lookup = Lookup(recipient);
                    byCard[recipient] = lookup;
                }

                return new NoteEntry(entry.Reference!, sent, entry.RelatedCardKey, entry.Text, entry.AtUtc, lookup(entry.Reference!));
            })];
        }, cancellationToken).ConfigureAwait(false);
    }

    private Func<string, NoteDelivery> Lookup(string cardKey)
    {
        if (string.IsNullOrEmpty(cardKey))
        {
            return _ => NoteDelivery.Gone;
        }

        HashSet<string> pending = new(mailbox.Pending(cardKey).Select(message => message.Id), StringComparer.Ordinal);
        Dictionary<string, DeliveryReceipt> delivered = mailbox.Delivered(cardKey)
            .GroupBy(receipt => receipt.Message.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        return id =>
        {
            if (pending.Contains(id))
            {
                return NoteDelivery.Queued;
            }

            if (!delivered.TryGetValue(id, out DeliveryReceipt? receipt))
            {
                return NoteDelivery.Gone;
            }

            return receipt.SeenUtc is { } seen
                ? new NoteDelivery(NoteDeliveryState.Seen, receipt.HookEvent, seen)
                : new NoteDelivery(NoteDeliveryState.Handed, receipt.HookEvent, receipt.DeliveredUtc);
        };
    }
}
