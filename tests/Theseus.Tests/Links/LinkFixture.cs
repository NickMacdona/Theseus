using Theseus.Core.Cards;
using Theseus.Core.Events;
using Theseus.Core.Links;
using Theseus.Core.Mailbox;
using Theseus.Tests.Events;

namespace Theseus.Tests.Links;

/// <summary>A link book over a temp folder, a real ledger behind a feed the test drives, and a watch list the test sets.</summary>
internal sealed class LinkFixture : IDisposable
{
    public const string W = "card-w";
    public const string B = "card-b";
    public const string C = "card-c";
    public const string SessionW = "a1a1a1a1-2222-4333-8444-555566667777";

    public const string Url124 = "https://example.test/sample-org/sample-repo/pullrequest/124";
    public const string Merge124 = "9f8e7d6ccccccccccccccccccccccccccccccccc";

    private readonly string _folder = Pr.TempFolder("links");

    public LinkFixture()
    {
        Data = new CardDataStore(Path.Combine(_folder, "cards"));
        Log = new CardLog(Path.Combine(_folder, "cards"));
        Kinds = new MessageKinds();

        foreach (MessageKindInfo kind in LinkBook.Kinds)
        {
            Kinds.Register(kind);
        }

        Mailbox = new FileSessionMailbox(Path.Combine(_folder, "mailbox"), Kinds);
        WatchStore = new CardWatchStore(Data);
        Watches = new WatchBook(WatchStore);
        WatchList = new CardWatchList(WatchStore, Watches, new WatchListBuilder(_ => [], Data, WatchStore));
        Book = NewBook();
    }

    public CardDataStore Data { get; }

    public CardLog Log { get; }

    public MessageKinds Kinds { get; }

    public FileSessionMailbox Mailbox { get; }

    public Pr.Clock Clock { get; } = new();

    public FakeFeed Feed { get; } = new();

    public CardWatchStore WatchStore { get; }

    public WatchBook Watches { get; }

    public CardWatchList WatchList { get; }

    public LinkBook Book { get; private set; }

    /// <summary>A second book over the same files, as after a restart. It replaces the first as the feed's subscriber.</summary>
    public LinkBook NewBook()
    {
        LinkBook book = new(Data, Log, Mailbox, Kinds, Clock, WatchList, Feed);

        Feed.ReplaceSubscribers(book.OnFactAsync);
        Book = book;

        return book;
    }

    public void Watch(string card, params string[] urls) =>
        Watches.Replace([.. Watches.Cards
            .Where(watch => watch.Card != card)
            .Select(watch => new CardWatchInputs(watch.Card, watch.Branch, watch.Repos, watch.PullRequests)),
            new CardWatchInputs(card, null, [], urls)]);

    public static PullRequestState Second(PullRequestStatus status = PullRequestStatus.Active, int minute = 0) =>
        Pr.State(status, merge: status == PullRequestStatus.Merged ? Merge124 : null, minute: minute, url: Url124, id: 124) with
        {
            PullRequest = new PullRequestRef(124, Url124, "Add the other thing", "refs/heads/feature/other", "refs/heads/main"),
        };

    public static PullRequestState Merged(int minute = 1) => Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: minute);

    public Task<LinkOutcome> LinkAsync(string card, LinkBlocker blocker, string? session = SessionW, string? reason = null) =>
        Book.LinkAsync(new LinkRequest(card, Title(card), blocker, reason, session), CancellationToken.None);

    public static LinkBlocker CardBlocker(string key) => LinkBlocker.Card(key, Title(key));

    public static string Title(string key) => key switch
    {
        W => "Waiting work",
        B => "Blocking work",
        C => "Third work",
        _ => key,
    };

    public async Task<BlockLink> LinkOfAsync(string id) =>
        (await Book.SnapshotAsync(CancellationToken.None)).Links.Single(view => view.Link.Id == id).Link;

    public async Task<List<CardLogEntry>> LogOfAsync(string card)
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
        WatchList.Dispose();
        Directory.Delete(_folder, recursive: true);
    }
}

/// <summary>A feed over a real ledger: each state the test plays derives the facts the real feed would hand on.</summary>
internal sealed class FakeFeed : IPullRequestFeed
{
    private readonly PullRequestLedger _ledger = new();
    private readonly List<Func<PullRequestFact, CancellationToken, Task>> _handlers = [];

    public List<PullRequestFact> Facts { get; } = [];

    public IDisposable Subscribe(Func<PullRequestFact, CancellationToken, Task> onFact)
    {
        _handlers.Add(onFact);

        return new Removal(() => _handlers.Remove(onFact));
    }

    public void ReplaceSubscribers(Func<PullRequestFact, CancellationToken, Task> onFact)
    {
        _handlers.Clear();
        _handlers.Add(onFact);
    }

    public IDisposable SubscribeThreads(Func<PullRequestThread, CancellationToken, Task> onThread) => new Removal(() => { });

    public Task<IReadOnlyList<PullRequestRecord>> RecordsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(_ledger.Records);

    public Task<PullRequestRecord?> FindAsync(string url, CancellationToken cancellationToken) =>
        Task.FromResult(_ledger.FindByUrl(url));

    /// <summary>Applies a state to the ledger and hands each fact it derives to the subscribers.</summary>
    public async Task PlayAsync(params PullRequestState[] states)
    {
        foreach (PullRequestState state in states)
        {
            foreach (PullRequestFact fact in _ledger.Apply(state).Facts)
            {
                Facts.Add(fact);
                await HandAsync(fact);
            }
        }
    }

    public async Task HandAsync(PullRequestFact fact)
    {
        foreach (Func<PullRequestFact, CancellationToken, Task> handler in _handlers.ToList())
        {
            await handler(fact, CancellationToken.None);
        }
    }

    private sealed class Removal(Action remove) : IDisposable
    {
        public void Dispose() => remove();
    }
}
