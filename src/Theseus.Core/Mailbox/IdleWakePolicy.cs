namespace Theseus.Core.Mailbox;

public sealed record IdleWakeDecision(bool Wake, string Reason);

/// <summary>
/// Whether a queued message justifies starting a turn in an idle session by typing into its tab.
/// Typing lands wherever the focus is, so it is kept for the few messages that cannot wait, and for
/// a moment when neither the session nor its user is in the middle of something.
/// </summary>
public static class IdleWakePolicy
{
    /// <summary>What is typed to start the turn. It carries nothing: the hook delivers the message.</summary>
    public const string Marker = "theseus-board";

    public static readonly TimeSpan IdleFor = TimeSpan.FromSeconds(20);

    public static readonly TimeSpan DefaultUserQuiet = TimeSpan.FromSeconds(5);

    /// <param name="status">What the session registry says the session is doing.</param>
    /// <param name="statusFor">How long it has said so, or null when that is not known.</param>
    /// <param name="sinceUserInput">How long since the user last typed or clicked anywhere.</param>
    /// <param name="userQuiet">How long the user must have left the keyboard and mouse alone.</param>
    public static IdleWakeDecision Decide(
        MessageUrgency urgency,
        string? status,
        TimeSpan? statusFor,
        TimeSpan sinceUserInput,
        TimeSpan userQuiet)
    {
        if (urgency != MessageUrgency.Interrupt)
        {
            return new IdleWakeDecision(false, "Left queued: only an interrupt wakes an idle session.");
        }

        if (string.Equals(status, "waiting", StringComparison.OrdinalIgnoreCase))
        {
            return new IdleWakeDecision(false, "Left queued: the session is waiting on its user, and a keystroke there would answer its question.");
        }

        if (!string.Equals(status, "idle", StringComparison.OrdinalIgnoreCase))
        {
            return new IdleWakeDecision(false, "Left queued: the session is not idle, so its own next turn will carry the message.");
        }

        if (statusFor is not { } idle || idle < IdleFor)
        {
            return new IdleWakeDecision(false, $"Left queued: the session has not been idle for {IdleFor.TotalSeconds:F0} seconds.");
        }

        if (sinceUserInput < userQuiet)
        {
            return new IdleWakeDecision(false, $"Left queued: the user typed or clicked within the last {userQuiet.TotalSeconds:F0} seconds.");
        }

        return new IdleWakeDecision(true, "Woken: an interrupt is waiting, the session is idle and the user is not typing.");
    }
}
