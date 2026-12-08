namespace Theseus.Core.Mailbox;

/// <summary>Which messages a hook event may carry, and how much text one delivery may hold.</summary>
public static class DeliveryPolicy
{
    /// <summary>
    /// The most text one hook invocation hands over, in characters. Claude Code starts truncating hook
    /// context at about five thousand; three thousand leaves room for the largest single message
    /// (text, token and pointer) and usually for two or three. What does not fit stays pending.
    /// </summary>
    public const int TotalBudget = 3072;

    public const string Separator = "\n\n";

    public static bool Allows(string? hookEvent, MessageKindInfo kind)
    {
        ArgumentNullException.ThrowIfNull(kind);

        return hookEvent switch
        {
            HookEvents.Stop or HookEvents.SubagentStop => kind.BlocksTurnEnd,
            HookEvents.PostToolUse => kind.DeliverMidTurn,
            HookEvents.SessionStart => kind.DeliverOnSessionStart,
            HookEvents.UserPromptSubmit => true,
            _ => false,
        };
    }

    /// <summary>The one text a session is given for everything claimed in one delivery, oldest first.</summary>
    public static string Render(IReadOnlyList<SessionMessage> messages) =>
        string.Join(Separator, messages.Select(message => message.Render()));
}
