using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Mailbox;

namespace Theseus.Core.Inbox;

/// <summary>What the owner does to an open item. Each refusal is an outcome, not an exception.</summary>
public interface IInboxOwner
{
    Task<InboxOutcome> AnswerAsync(string cardKey, string id, string answer, CancellationToken cancellationToken);

    Task<InboxOutcome> MarkDoneAsync(string cardKey, string id, string? note, CancellationToken cancellationToken);

    Task<InboxOutcome> DropAsync(string cardKey, string id, CancellationToken cancellationToken);
}

/// <summary>
/// The single route by which items enter and leave the inbox: the store changes, the card log
/// records it, and when the owner closes an item the asking card is told through its mailbox.
/// </summary>
public sealed class InboxService : IInboxOwner
{
    public const string PointerFolder = "inbox";

    private readonly IInbox _inbox;
    private readonly ICardLog _log;
    private readonly ISessionMailbox _mailbox;
    private readonly MessageKinds _kinds;
    private readonly ISystemClock _clock;
    private readonly CardPaths _paths;

    /// <param name="cardsRoot">Where answers too long for one message are written, under each card's folder.</param>
    public InboxService(
        IInbox inbox, ICardLog log, ISessionMailbox mailbox, MessageKinds kinds, ISystemClock clock, string cardsRoot)
    {
        _inbox = inbox;
        _log = log;
        _mailbox = mailbox;
        _kinds = kinds;
        _clock = clock;
        _paths = new CardPaths(cardsRoot);
    }

    public IInbox Inbox => _inbox;

    /// <summary>Records a question, or returns the same question already open on the card.</summary>
    /// <returns>The item, or why it was refused.</returns>
    public Task<(InboxAdded? Added, string? Refusal)> AskAsync(
        string cardKey, string sessionId, string? question, IReadOnlyList<string> options, CancellationToken cancellationToken) =>
        AddAsync(cardKey, sessionId, InboxItemKind.Question, question, options, cancellationToken);

    public Task<(InboxAdded? Added, string? Refusal)> AddStepAsync(
        string cardKey, string sessionId, string? description, CancellationToken cancellationToken) =>
        AddAsync(cardKey, sessionId, InboxItemKind.Step, description, [], cancellationToken);

    public async Task<InboxOutcome> AnswerAsync(string cardKey, string id, string answer, CancellationToken cancellationToken)
    {
        // An answer the store would refuse goes straight to it, so no message is sent and taken back.
        if (string.IsNullOrWhiteSpace(answer) || answer.Length > InboxText.MaxAnswerLength
            || await OpenAsync(cardKey, id, cancellationToken).ConfigureAwait(false) is not { } item)
        {
            return await _inbox.AnswerAsync(cardKey, id, answer, _clock.UtcNow, cancellationToken).ConfigureAwait(false);
        }

        string text = InboxMessages.Answered(item, answer.Trim());

        return await CloseAndTellAsync(item, InboxMessages.AnswerKind,
            text.Length <= SessionMessage.MaxTextLength ? (text, null) : (InboxMessages.AnswerInFile(item), answer.Trim()),
            now => _inbox.AnswerAsync(cardKey, id, answer, now, cancellationToken),
            "inbox.answered", closed => $"Answered \"{InboxText.Gist(closed.Text)}\": {InboxText.FirstLine(closed.Answer!)}",
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<InboxOutcome> MarkDoneAsync(string cardKey, string id, string? note, CancellationToken cancellationToken)
    {
        if (note is { Length: > InboxText.MaxAnswerLength }
            || await OpenAsync(cardKey, id, cancellationToken).ConfigureAwait(false) is not { } item)
        {
            return await _inbox.MarkDoneAsync(cardKey, id, note, _clock.UtcNow, cancellationToken).ConfigureAwait(false);
        }

        string? trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        string text = InboxMessages.Done(item, trimmed);

        return await CloseAndTellAsync(item, InboxMessages.StepDoneKind,
            text.Length <= SessionMessage.MaxTextLength ? (text, null) : (InboxMessages.DoneWithNoteInFile(item), trimmed),
            now => _inbox.MarkDoneAsync(cardKey, id, note, now, cancellationToken),
            "inbox.done", closed => $"Done \"{InboxText.Gist(closed.Text)}\"",
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<InboxOutcome> DropAsync(string cardKey, string id, CancellationToken cancellationToken)
    {
        if (await OpenAsync(cardKey, id, cancellationToken).ConfigureAwait(false) is not { } item)
        {
            return await _inbox.DropAsync(cardKey, id, _clock.UtcNow, cancellationToken).ConfigureAwait(false);
        }

        return await CloseAndTellAsync(item, InboxMessages.DroppedKind, (InboxMessages.Dropped(item), null),
            now => _inbox.DropAsync(cardKey, id, now, cancellationToken),
            "inbox.dropped", closed => $"Dropped \"{InboxText.Gist(closed.Text)}\"",
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The session closes its own card's item. The session asked for this, so nothing is sent to it.</summary>
    public async Task<InboxOutcome> WithdrawAsync(string cardKey, string id, CancellationToken cancellationToken)
    {
        InboxOutcome outcome = await _inbox.WithdrawAsync(cardKey, id, _clock.UtcNow, cancellationToken).ConfigureAwait(false);

        if (outcome.Item is { } closed)
        {
            await LogAsync(closed, "inbox.withdrawn", $"Withdrawn by the session: \"{InboxText.Gist(closed.Text)}\"", cancellationToken)
                .ConfigureAwait(false);
        }

        return outcome;
    }

    private async Task<(InboxAdded? Added, string? Refusal)> AddAsync(
        string cardKey,
        string sessionId,
        InboxItemKind kind,
        string? text,
        IReadOnlyList<string> options,
        CancellationToken cancellationToken)
    {
        string? refusal = InboxText.RefuseText(text, kind == InboxItemKind.Question ? "question" : "description")
                          ?? InboxText.RefuseOptions(options);

        if (refusal is not null)
        {
            return (null, refusal);
        }

        InboxAdded added = await _inbox.AddAsync(
            new InboxRequest(cardKey, sessionId, kind, text!, options, _clock.UtcNow), cancellationToken).ConfigureAwait(false);

        string gist = InboxText.Gist(added.Item.Text);
        (string logKind, string logText) = (kind, added.AlreadyOpen) switch
        {
            (_, true) => ("inbox.asked-again", $"Asked again ({added.Item.AskedCount} times): \"{gist}\""),
            (InboxItemKind.Question, false) => ("inbox.asked", $"Asked: \"{gist}\""),
            _ => ("inbox.step", $"Step for the owner: \"{gist}\""),
        };

        await LogAsync(added.Item, logKind, logText, cancellationToken).ConfigureAwait(false);

        return (added, null);
    }

    private async Task<InboxItem?> OpenAsync(string cardKey, string id, CancellationToken cancellationToken) =>
        await _inbox.FindAsync(cardKey, id, cancellationToken).ConfigureAwait(false) is { IsOpen: true } item ? item : null;

    /// <summary>
    /// Enqueues first and closes second, so an item is never closed without its card being told. If
    /// the close is refused (another hand closed it first) or fails, the message is taken back.
    /// </summary>
    private async Task<InboxOutcome> CloseAndTellAsync(
        InboxItem item,
        string kind,
        (string Text, string? Detail) frame,
        Func<DateTimeOffset, Task<InboxOutcome>> close,
        string logKind,
        Func<InboxItem, string> logText,
        CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.UtcNow;
        string? pointer = null;

        if (frame.Detail is { } detail)
        {
            pointer = Path.Combine(_paths.FolderFor(item.CardKey), PointerFolder, $"{item.Id}.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(pointer)!);
            await File.WriteAllTextAsync(pointer, detail, cancellationToken).ConfigureAwait(false);
        }

        SessionMessage message = _kinds.Create(item.CardKey, null, kind, frame.Text, now, pointer: pointer) with
        {
            Attributes = new Dictionary<string, string> { ["inboxItem"] = item.Id },
        };

        await _mailbox.EnqueueAsync(message, cancellationToken).ConfigureAwait(false);

        InboxOutcome outcome;

        try
        {
            outcome = await close(now).ConfigureAwait(false);
        }
        catch
        {
            _mailbox.Withdraw(message.Id, now);

            throw;
        }

        if (outcome.Item is not { } closed)
        {
            _mailbox.Withdraw(message.Id, now);

            return outcome;
        }

        await LogAsync(closed, logKind, logText(closed), cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    private Task LogAsync(InboxItem item, string kind, string text, CancellationToken cancellationToken) =>
        _log.AppendAsync(item.CardKey, new CardLogEntry(_clock.UtcNow, kind, text, null, item.Id), cancellationToken);
}
