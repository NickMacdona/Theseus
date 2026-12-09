using System.Text.Json.Serialization;

namespace Theseus.Core.Inbox;

public enum InboxItemKind
{
    /// <summary>A question for the owner, optionally with short answers to choose from.</summary>
    Question,

    /// <summary>Something only a person can do.</summary>
    Step,
}

public enum InboxItemState
{
    Open,

    Answered,

    Done,

    /// <summary>Closed without an answer, by the owner or withdrawn by the session.</summary>
    Dropped,
}

public enum InboxClosedBy
{
    Owner,

    Session,
}

/// <summary>One thing a session is waiting on the owner for.</summary>
/// <param name="SessionId">The session that asked. Answers go to the card, whichever of its sessions runs next.</param>
/// <param name="AskedCount">How many times the same question was put while it was open.</param>
/// <param name="Answer">The answer to a question, or the owner's note on a step marked done.</param>
public sealed record InboxItem(
    string Id,
    string CardKey,
    string SessionId,
    InboxItemKind Kind,
    string Text,
    IReadOnlyList<string> Options,
    DateTimeOffset CreatedUtc,
    InboxItemState State,
    int AskedCount,
    DateTimeOffset LastAskedUtc,
    string? Answer,
    DateTimeOffset? ClosedUtc,
    InboxClosedBy? ClosedBy)
{
    [JsonIgnore]
    public bool IsOpen => State == InboxItemState.Open;
}

/// <param name="AlreadyOpen">The same text was already open on the card, and that item was returned instead of a new one.</param>
public sealed record InboxAdded(InboxItem Item, bool AlreadyOpen);

/// <summary>The result of closing an item: the item as it now stands, or why it could not be closed.</summary>
public sealed record InboxOutcome(InboxItem? Item, string? Refusal)
{
    public bool Succeeded => Refusal is null;

    public static InboxOutcome Closed(InboxItem item) => new(item, null);

    public static InboxOutcome Refused(string refusal) => new(null, refusal);
}

/// <summary>What a session asks to be recorded.</summary>
public sealed record InboxRequest(
    string CardKey,
    string SessionId,
    InboxItemKind Kind,
    string Text,
    IReadOnlyList<string> Options,
    DateTimeOffset AtUtc);
