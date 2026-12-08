namespace Theseus.Core.Mailbox;

/// <summary>A message that was handed to a session, and what is known about the handing over.</summary>
/// <param name="SessionId">The session that took it.</param>
/// <param name="HookEvent">The hook event that carried it.</param>
/// <param name="SeenUtc">When its token was found in the session's transcript, once it has been.</param>
public sealed record DeliveryReceipt(
    SessionMessage Message,
    string SessionId,
    string HookEvent,
    DateTimeOffset DeliveredUtc,
    DateTimeOffset? SeenUtc);
