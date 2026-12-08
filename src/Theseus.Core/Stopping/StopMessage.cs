using Theseus.Core.Mailbox;

namespace Theseus.Core.Stopping;

/// <summary>A stop request as a mailbox message of kind <see cref="MessageKinds.Stop"/>, and back again.</summary>
public static class StopMessage
{
    public const string TitleAttribute = "workstreamTitle";

    public const string HandoffAttribute = "handoffPath";

    /// <summary>Set when the request was too long for a message, so its words are in the pointer file.</summary>
    public const string TextInPointerAttribute = "textInPointer";

    public const string TextInPointerNotice =
        "Stop request from the board. The whole request is in the file named below: read it now and do what it says.";

    public static bool IsStop(SessionMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return string.Equals(message.Kind, MessageKinds.Stop, StringComparison.Ordinal);
    }

    /// <param name="detailPath">Where the request's text was written when it is over the message limit, otherwise null.</param>
    public static SessionMessage From(PendingStopRequest request, string id, string? detailPath)
    {
        ArgumentNullException.ThrowIfNull(request);

        Dictionary<string, string> attributes = new() { [TitleAttribute] = request.WorkstreamTitle };

        if (request.HandoffPath is { } handoff)
        {
            attributes[HandoffAttribute] = handoff;
        }

        if (detailPath is not null)
        {
            attributes[TextInPointerAttribute] = "true";
        }

        return new SessionMessage(
            id,
            request.WorkstreamKey,
            request.SessionId,
            MessageKinds.Stop,
            detailPath is null ? request.Text : TextInPointerNotice,
            request.RequestedUtc,
            request.ExpiresUtc,
            MessageKinds.StopKind.DefaultUrgency,
            detailPath)
        {
            Attributes = attributes,
        };
    }

    /// <param name="readDetail">Reads a pointer file, for a request whose text did not fit in the message.</param>
    public static PendingStopRequest? ToRequest(SessionMessage message, Func<string, string?> readDetail)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(readDetail);

        if (!IsStop(message) || message.SessionId is null)
        {
            return null;
        }

        string text = message.Attributes.ContainsKey(TextInPointerAttribute) && message.Pointer is { } pointer
            ? readDetail(pointer) ?? message.Text
            : message.Text;

        return new PendingStopRequest(
            message.SessionId,
            message.CardKey,
            message.Attributes.GetValueOrDefault(TitleAttribute, message.CardKey),
            text,
            message.CreatedUtc,
            message.ExpiresUtc ?? DateTimeOffset.MaxValue)
        {
            HandoffPath = message.Attributes.GetValueOrDefault(HandoffAttribute),
        };
    }

    /// <summary>
    /// The delivered message that may lead to this session being closed: the latest one of kind stop
    /// that was addressed to it. Every other kind of delivered message is a message, not a stop, and
    /// typing /exit after one would close a session nobody asked to stop.
    /// </summary>
    public static DeliveryReceipt? DeliveredStop(IReadOnlyList<DeliveryReceipt> delivered, string? sessionId)
    {
        ArgumentNullException.ThrowIfNull(delivered);

        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return null;
        }

        return delivered
            .Where(receipt => IsStop(receipt.Message)
                              && string.Equals(receipt.Message.SessionId, sessionId, StringComparison.OrdinalIgnoreCase))
            .MaxBy(receipt => receipt.DeliveredUtc);
    }
}
