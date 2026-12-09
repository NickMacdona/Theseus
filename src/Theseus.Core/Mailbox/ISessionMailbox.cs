namespace Theseus.Core.Mailbox;

/// <summary>
/// The single route by which the board puts text in front of a session. Messages wait per card,
/// in order, until a hook running inside one of the card's sessions claims them.
/// </summary>
public interface ISessionMailbox
{
    /// <exception cref="InvalidOperationException">The message's kind is not registered.</exception>
    /// <exception cref="ArgumentException">The text is over <see cref="SessionMessage.MaxTextLength"/>, or a field is not usable.</exception>
    Task EnqueueAsync(SessionMessage message, CancellationToken cancellationToken);

    /// <summary>Every card that has ever been sent a message.</summary>
    IReadOnlyList<string> Cards();

    /// <summary>What is waiting for a card, oldest first.</summary>
    IReadOnlyList<SessionMessage> Pending(string cardKey);

    /// <summary>
    /// Takes everything the hook event may carry to this session, oldest first, up to
    /// <see cref="DeliveryPolicy.TotalBudget"/>. A message is returned to exactly one caller however
    /// many claim at once.
    /// </summary>
    IReadOnlyList<SessionMessage> Claim(string cardKey, string sessionId, string hookEvent, DateTimeOffset now);

    /// <summary>Takes one named message whatever its kind allows, or nothing when another caller already has.</summary>
    SessionMessage? ClaimOne(string messageId, string sessionId, string hookEvent, DateTimeOffset now);

    /// <summary>What has been handed to a card's sessions and not yet closed, oldest first.</summary>
    IReadOnlyList<DeliveryReceipt> Delivered(string cardKey);

    /// <summary>
    /// Takes back a message nobody has claimed, keeping it on disk as withdrawn. A claimed message
    /// cannot be taken back.
    /// </summary>
    bool Withdraw(string messageId, DateTimeOffset now);

    /// <summary>Records that a delivered message's token was found in the session's transcript.</summary>
    void Confirm(string messageId, DateTimeOffset seenUtc);

    /// <summary>Finishes with a delivered message, keeping it on disk with the reason.</summary>
    bool Close(string messageId, string reason, DateTimeOffset now);

    /// <summary>
    /// Sets aside pending messages whose time has passed, recording each as expired, and says how
    /// many. Also prunes closed, expired and delivered records older than the retention period.
    /// </summary>
    int Sweep(DateTimeOffset now);

    /// <summary>What expired for a card before any session claimed it, oldest first.</summary>
    IReadOnlyList<SetAsideMessage> Expired(string cardKey);

    /// <summary>What was closed after delivery for a card, oldest first.</summary>
    IReadOnlyList<SetAsideMessage> Closed(string cardKey);

    /// <summary>What was taken back for a card before any session claimed it, oldest first.</summary>
    IReadOnlyList<SetAsideMessage> Withdrawn(string cardKey);
}
