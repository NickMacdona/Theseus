using System.Globalization;
using Theseus.Core.Mailbox;

namespace Theseus.App.Features.Delivery;

internal enum MessageState
{
    Queued,
    Handed,
    Seen,
    Expired,
    Withdrawn,
    Closed,
}

/// <summary>One message sent to a card, of any kind, and where it has got to.</summary>
/// <param name="Detail">What is known about its state: by which hook event and when, or why it was set aside.</param>
internal sealed record DeliveryRow(
    string Id,
    string Kind,
    string FirstLine,
    MessageState State,
    string Detail,
    DateTimeOffset CreatedUtc)
{
    private const int FirstLineLength = 120;

    public static string FirstLineOf(string text)
    {
        string line = text.Split('\n', 2)[0].TrimEnd('\r');

        return line.Length <= FirstLineLength ? line : line[..FirstLineLength] + "...";
    }

    public static string Time(DateTimeOffset at) =>
        at.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    public static DeliveryRow Pending(SessionMessage message, DateTimeOffset now) =>
        message.ExpiresUtc is { } expires && expires <= now
            ? new DeliveryRow(message.Id, message.Kind, FirstLineOf(message.Text), MessageState.Expired,
                $"Expired at {Time(expires)}, not yet set aside", message.CreatedUtc)
            : new DeliveryRow(message.Id, message.Kind, FirstLineOf(message.Text), MessageState.Queued,
                $"Queued at {Time(message.CreatedUtc)}", message.CreatedUtc);

    public static DeliveryRow Delivered(DeliveryReceipt receipt)
    {
        SessionMessage message = receipt.Message;
        string handed = $"Handed by {receipt.HookEvent} at {Time(receipt.DeliveredUtc)}";

        return receipt.SeenUtc is { } seen
            ? new DeliveryRow(message.Id, message.Kind, FirstLineOf(message.Text), MessageState.Seen,
                $"{handed}; seen in the transcript at {Time(seen)}", message.CreatedUtc)
            : new DeliveryRow(message.Id, message.Kind, FirstLineOf(message.Text), MessageState.Handed, handed, message.CreatedUtc);
    }

    public static DeliveryRow SetAside(SetAsideMessage record, MessageState state) =>
        new(record.Message.Id, record.Message.Kind, FirstLineOf(record.Message.Text), state,
            $"{state} at {Time(record.AtUtc)}: {record.Reason}", record.Message.CreatedUtc);

    public static DeliveryRow Withdrawn(SetAsideMessage record) =>
        new(record.Message.Id, record.Message.Kind, FirstLineOf(record.Message.Text), MessageState.Withdrawn,
            $"Withdrawn at {Time(record.AtUtc)}", record.Message.CreatedUtc);
}
