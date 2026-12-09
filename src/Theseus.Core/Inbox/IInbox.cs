namespace Theseus.Core.Inbox;

/// <summary>
/// Everything sessions are waiting on the owner for, kept per card. Safe to call from tool-server
/// threads and the UI at once. Closing an item that is not open is a refusal, never an exception.
/// </summary>
public interface IInbox
{
    /// <summary>
    /// Records a question or step. When an open item of the same kind on the same card has the same
    /// normalised text (<see cref="InboxText.Normalise"/>), that item is returned with its asked count raised.
    /// </summary>
    /// <exception cref="ArgumentException">The text or options are not acceptable (<see cref="InboxText"/>).</exception>
    Task<InboxAdded> AddAsync(InboxRequest request, CancellationToken cancellationToken);

    /// <summary>Every open item on every card, oldest first.</summary>
    Task<IReadOnlyList<InboxItem>> ListOpenAsync(CancellationToken cancellationToken);

    /// <summary>A card's open items and its most recently closed ones, oldest first.</summary>
    Task<IReadOnlyList<InboxItem>> ListForCardAsync(string cardKey, CancellationToken cancellationToken);

    Task<InboxItem?> FindAsync(string cardKey, string id, CancellationToken cancellationToken);

    /// <summary>Answers an open question.</summary>
    Task<InboxOutcome> AnswerAsync(string cardKey, string id, string answer, DateTimeOffset atUtc, CancellationToken cancellationToken);

    /// <summary>Marks an open step done, with the owner's note when there is one.</summary>
    Task<InboxOutcome> MarkDoneAsync(string cardKey, string id, string? note, DateTimeOffset atUtc, CancellationToken cancellationToken);

    /// <summary>The owner closes an open item without an answer.</summary>
    Task<InboxOutcome> DropAsync(string cardKey, string id, DateTimeOffset atUtc, CancellationToken cancellationToken);

    /// <summary>The asking card no longer needs an open item.</summary>
    Task<InboxOutcome> WithdrawAsync(string cardKey, string id, DateTimeOffset atUtc, CancellationToken cancellationToken);
}
