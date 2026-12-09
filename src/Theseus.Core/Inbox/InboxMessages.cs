using Theseus.Core.Mailbox;

namespace Theseus.Core.Inbox;

/// <summary>
/// What the asking card is told when the owner closes one of its items. Each is a fact in a fixed
/// frame; the asking session is usually idle and waiting for it, so each kind is an interrupt.
/// </summary>
public static class InboxMessages
{
    public const string AnswerKind = "inbox.answer";

    public const string StepDoneKind = "inbox.step-done";

    public const string DroppedKind = "inbox.dropped";

    public static IReadOnlyList<MessageKindInfo> Kinds { get; } =
    [
        new(AnswerKind, MessageUrgency.Interrupt, DeliverMidTurn: true),
        new(StepDoneKind, MessageUrgency.Interrupt, DeliverMidTurn: true),
        new(DroppedKind, MessageUrgency.Interrupt, DeliverMidTurn: true),
    ];

    public static string Answered(InboxItem item, string answer) =>
        $"Answer to inbox item {item.Id} (\"{InboxText.Gist(item.Text)}\"): {answer}";

    public static string AnswerInFile(InboxItem item) =>
        $"Answer to inbox item {item.Id} (\"{InboxText.Gist(item.Text)}\") is in the file named below.";

    public static string Done(InboxItem item, string? note) => string.IsNullOrWhiteSpace(note)
        ? $"Inbox item {item.Id} (\"{InboxText.Gist(item.Text)}\") is done."
        : $"Inbox item {item.Id} (\"{InboxText.Gist(item.Text)}\") is done. Note: {note}";

    public static string DoneWithNoteInFile(InboxItem item) =>
        $"Inbox item {item.Id} (\"{InboxText.Gist(item.Text)}\") is done. The owner's note is in the file named below.";

    public static string Dropped(InboxItem item) =>
        $"Inbox item {item.Id} (\"{InboxText.Gist(item.Text)}\") was dropped without an answer.";
}
