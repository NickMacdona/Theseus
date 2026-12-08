namespace Theseus.Core.Mailbox;

/// <summary>What a kind of message is allowed to do to the session it is delivered to.</summary>
/// <param name="DefaultUrgency">The urgency a message of this kind is given when its sender does not choose.</param>
/// <param name="DeliverMidTurn">Whether it may arrive between two tool calls of a working session.</param>
/// <param name="BlocksTurnEnd">Whether it may refuse a session the end of its turn, so that it acts on the message at once.</param>
/// <param name="DeliverOnSessionStart">Whether it may arrive as a session starts, resumes or clears.</param>
public sealed record MessageKindInfo(
    string Kind,
    MessageUrgency DefaultUrgency,
    bool DeliverMidTurn,
    bool BlocksTurnEnd = false,
    bool DeliverOnSessionStart = true);
