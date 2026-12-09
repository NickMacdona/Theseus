namespace Theseus.Core.Events;

public enum EventSourceHealth
{
    Ok,
    Degraded,
}

/// <summary>One line of an event source's output, read: exactly one of the nested kinds.</summary>
public abstract record EventLine
{
    private EventLine()
    {
    }

    public sealed record State(PullRequestState Value) : EventLine;

    public sealed record Thread(PullRequestThread Value) : EventLine;

    public sealed record Status(EventSourceHealth Health, string Message) : EventLine;

    /// <summary>A line that is not valid JSON, has an unknown type or version, or lacks what its type needs.</summary>
    public sealed record Skipped(string Reason) : EventLine;
}
