namespace Theseus.Core.Mailbox;

/// <summary>Whether a message may start a turn in an idle session, or waits for the session's next one.</summary>
public enum MessageUrgency
{
    Normal,

    Interrupt,
}
