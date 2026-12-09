using Theseus.Core.Cards;
using Theseus.Core.Locks;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Tests.Inbox;

namespace Theseus.Tests.Locks;

/// <summary>The locks over real files in a temp folder, with a clock the test moves and times shown in UTC.</summary>
internal sealed class LockBed : IDisposable
{
    public const string Stack = "sample-stack";
    public const string Printer = "sample-printer";

    public static readonly LockCard CardA = new("card-a", "Card A");
    public static readonly LockCard CardB = new("card-b", "Card B");
    public static readonly LockCard CardC = new("card-c", "Card C");

    public static readonly IReadOnlyList<PackLock> Definitions =
    [
        new(Stack, [@"\bsample-stack-reset\b", "docker compose .* up"]),
        new(Printer, ["print-sample"]),
    ];

    public LockBed()
    {
        Root = Path.Combine(Path.GetTempPath(), $"theseus-locks-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Root);
        DataDirectory = Path.Combine(Root, "data");
        CardsRoot = Path.Combine(DataDirectory, "cards");
        Paths = LockPaths.In(DataDirectory);
        Clock = new MovableClock(new DateTimeOffset(2030, 1, 2, 9, 0, 0, TimeSpan.Zero));
        Kinds = new MessageKinds();

        foreach (MessageKindInfo kind in LockMessages.Kinds)
        {
            Kinds.Register(kind);
        }

        Mailbox = new FileSessionMailbox(Path.Combine(DataDirectory, "mailbox"), Kinds);
        Log = new CardLog(CardsRoot);
        Store = NewStore();
        Store.PrepareAsync(CancellationToken.None).GetAwaiter().GetResult();
        Service = NewService(Store);
    }

    public string Root { get; }

    public string DataDirectory { get; }

    public string CardsRoot { get; }

    public LockPaths Paths { get; }

    public MovableClock Clock { get; }

    public MessageKinds Kinds { get; }

    public FileSessionMailbox Mailbox { get; }

    public CardLog Log { get; }

    public LockStore Store { get; }

    public LockService Service { get; }

    public LockStore NewStore() => new(Paths, Definitions);

    public LockService NewService(LockStore store) => new(store, Log, Mailbox, Kinds, Clock, TimeZoneInfo.Utc);

    public async Task<LockState> StateAsync(string name = Stack) =>
        (await Service.ListAsync(CancellationToken.None)).Single(state => state.Name == name);

    public async Task<IReadOnlyList<CardLogEntry>> LogAsync(LockCard card)
    {
        List<CardLogEntry> entries = [];

        await foreach (CardLogEntry entry in Log.ReadAsync(card.Key, CancellationToken.None))
        {
            entries.Add(entry);
        }

        return entries;
    }

    public IReadOnlyList<SessionMessage> Pending(LockCard card) => Mailbox.Pending(card.Key);

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
