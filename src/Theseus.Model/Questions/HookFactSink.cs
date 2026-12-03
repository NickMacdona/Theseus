namespace Theseus.Model.Questions;

/// <summary>
/// The hook's side of the inbox for one run: posts facts with times that keep the order they were posted in, even when
/// the hook posts more than one in the same instant.
/// </summary>
public sealed class HookFactSink
{
    private readonly HookInbox _inbox;
    private DateTimeOffset _next;

    /// <summary>For one run of the hook.</summary>
    public HookFactSink(HookInbox inbox, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(inbox);
        _inbox = inbox;
        _next = now;
    }

    /// <summary>The inbox it posts to.</summary>
    public HookInbox Inbox => _inbox;

    /// <summary>Posts a fact about a session.</summary>
    public void Post(string? sessionId, HookFactKind kind, string? text = null)
    {
        if (sessionId is null)
        {
            return;
        }

        _inbox.Post(new HookFact(sessionId, kind, text, _next));
        _next = _next.AddTicks(1);
    }
}
