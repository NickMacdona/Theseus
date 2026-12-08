namespace Theseus.Core.Mailbox;

/// <summary>
/// A message as it lies on disk. The kind's rules are written beside it because the hook that claims
/// it is another process, which never saw the registrations.
/// </summary>
internal sealed record StoredMessage(SessionMessage Message, MessageKindInfo Rules)
{
    public StoredReceipt? Receipt { get; init; }

    public StoredClosure? Closure { get; init; }
}

internal sealed record StoredReceipt(string SessionId, string HookEvent, DateTimeOffset DeliveredUtc, DateTimeOffset? SeenUtc);

internal sealed record StoredClosure(string Reason, DateTimeOffset AtUtc);
