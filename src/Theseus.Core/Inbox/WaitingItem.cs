namespace Theseus.Core.Inbox;

public enum WaitingKind
{
    Question,

    Step,

    Proposal,
}

/// <summary>One thing waiting on the owner, from the inbox or from a guest, as the owner is told about it.</summary>
/// <param name="Key">Names this thing and no other, ever: an announcement is remembered by it across restarts.</param>
/// <param name="Text">The question, the step, or the proposed card's title.</param>
public sealed record WaitingItem(string Key, WaitingKind Kind, string CardKey, string CardTitle, string Text)
{
    public static WaitingItem From(InboxItem item, string cardTitle)
    {
        ArgumentNullException.ThrowIfNull(item);

        return new WaitingItem(
            KeyFor("inbox", item.CardKey, item.Id, item.CreatedUtc),
            item.Kind == InboxItemKind.Question ? WaitingKind.Question : WaitingKind.Step,
            item.CardKey,
            cardTitle,
            item.Text);
    }

    public static WaitingItem ForProposal(string cardKey, string id, DateTimeOffset createdUtc, string cardTitle, string title) =>
        new(KeyFor("proposal", cardKey, id, createdUtc), WaitingKind.Proposal, cardKey, cardTitle, title);

    private static string KeyFor(string source, string cardKey, string id, DateTimeOffset createdUtc) =>
        $"{source}/{cardKey.ToUpperInvariant()}/{id.ToUpperInvariant()}/{createdUtc.UtcTicks}";
}
