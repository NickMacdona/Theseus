namespace Theseus.Core.Mailbox;

/// <summary>A message no longer in play (expired, closed or withdrawn), with why and when it was set aside.</summary>
public sealed record SetAsideMessage(SessionMessage Message, string Reason, DateTimeOffset AtUtc);
