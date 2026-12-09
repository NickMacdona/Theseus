using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Inbox;
using Theseus.Core.Mailbox;

namespace Theseus.Tests.Inbox;

/// <summary>The inbox over real stores in a temp folder, with a clock the test moves.</summary>
internal sealed class InboxBed : IDisposable
{
    public const string Card = "card-one";
    public const string OtherCard = "card-two";
    public const string Session = "session-1";

    public InboxBed()
    {
        Root = Path.Combine(Path.GetTempPath(), $"theseus-inbox-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Root);
        CardsRoot = Path.Combine(Root, "cards");
        Clock = new MovableClock(new DateTimeOffset(2030, 1, 2, 9, 0, 0, TimeSpan.Zero));
        Kinds = new MessageKinds();

        foreach (MessageKindInfo kind in InboxMessages.Kinds)
        {
            Kinds.Register(kind);
        }

        Mailbox = new FileSessionMailbox(Path.Combine(Root, "mailbox"), Kinds);
        Store = new CardDataStore(CardsRoot);
        Log = new CardLog(CardsRoot);
        Inbox = new CardInbox(Store);
        Service = new InboxService(Inbox, Log, Mailbox, Kinds, Clock, CardsRoot);
    }

    public string Root { get; }

    public string CardsRoot { get; }

    public MovableClock Clock { get; }

    public MessageKinds Kinds { get; }

    public FileSessionMailbox Mailbox { get; }

    public CardDataStore Store { get; }

    public CardLog Log { get; }

    public CardInbox Inbox { get; }

    public InboxService Service { get; }

    public async Task<InboxItem> AskAsync(string text, string card = Card, params string[] options)
    {
        (InboxAdded? added, string? refusal) = await Service.AskAsync(card, Session, text, options, CancellationToken.None);

        Assert.That(refusal, Is.Null);

        return added!.Item;
    }

    public async Task<InboxItem> StepAsync(string text, string card = Card)
    {
        (InboxAdded? added, string? refusal) = await Service.AddStepAsync(card, Session, text, CancellationToken.None);

        Assert.That(refusal, Is.Null);

        return added!.Item;
    }

    public InboxRequest Request(string text, InboxItemKind kind = InboxItemKind.Question, string card = Card) =>
        new(card, Session, kind, text, [], Clock.UtcNow);

    public async Task<IReadOnlyList<CardLogEntry>> LogAsync(string card = Card)
    {
        List<CardLogEntry> entries = [];

        await foreach (CardLogEntry entry in Log.ReadAsync(card, CancellationToken.None))
        {
            entries.Add(entry);
        }

        return entries;
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

internal sealed class MovableClock(DateTimeOffset start) : ISystemClock
{
    public DateTimeOffset UtcNow { get; set; } = start;

    public void Advance(TimeSpan by) => UtcNow += by;
}
