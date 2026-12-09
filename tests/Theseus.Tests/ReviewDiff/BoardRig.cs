using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Events;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Pack;
using Theseus.Core.Review;
using Theseus.Tests.Events;
using Theseus.Tests.Streams;

namespace Theseus.Tests.ReviewDiff;

/// <summary>
/// Board review over a temp folder: real card files, card log, mailbox and thread store, a settable
/// clock, a git sandbox for the tests that need a repository, a scripted pack action runner, the
/// real pull request feed and a fixed watch list. Synthetic diffs otherwise.
/// </summary>
internal sealed class BoardRig : IDisposable
{
    public const string Card = "card-one";

    public const string SessionId = "8a8a8a8a-1111-4222-8333-444455556666";

    public const string Repo = Pr.Repo;

    public const string Branch = "feature/sample";

    public const string File = "src/sample/File.cs";

    public const string Ask = "Why does this loop start at one rather than zero?";

    public BoardRig(PackBinding? pack = null, bool watching = true)
    {
        Git = new GitSandbox();
        Folder = Git.Root;
        Clock = new Pr.Clock();
        Kinds = new MessageKinds();

        foreach (MessageKindInfo kind in ReviewService.Kinds)
        {
            Kinds.Register(kind);
        }

        Data = new CardDataStore(CardsRoot);
        Log = new CardLog(CardsRoot);
        Mailbox = new FileSessionMailbox(Path.Combine(Folder, "mailbox"), Kinds);
        Store = new BoardThreadStore(Data);
        Diffs = new DiffReader(Git.Runner, Data, ["main"], DiffLimits.Default);
        Feed = new PullRequestFeed(new PullRequestLedgerFile(Path.Combine(Folder, "ledger.json")), Clock);
        Ledger = new ReviewCardLedger(Data, session => session == SessionId ? Card : null, () => Clock.UtcNow, TimeSpan.FromHours(24), 4000);
        Runner = new ScriptedRunner();
        Watches = new FixedWatchList(watching ? [new CardWatch(Card, Branch, [new WatchedRepo(Repo, "https://example.test/sample-org/sample-repo")], [])] : []);
        Mirroring = new BoardMirroring(pack ?? MirrorPack(), Runner, Watches, Feed, Ledger);
        Service = new BoardReviewService(Store, Diffs, Mailbox, Kinds, Log, Clock, CardsRoot, Mirroring);
        Tools = BoardReviewTools.Create(Service, Queue);
    }

    public GitSandbox Git { get; }

    public string Folder { get; }

    public string CardsRoot => Path.Combine(Folder, "cards");

    public Pr.Clock Clock { get; }

    public MessageKinds Kinds { get; }

    public CardDataStore Data { get; }

    public CardLog Log { get; }

    public FileSessionMailbox Mailbox { get; }

    public BoardThreadStore Store { get; }

    public DiffReader Diffs { get; }

    public PullRequestFeed Feed { get; }

    public ReviewCardLedger Ledger { get; }

    public ScriptedRunner Runner { get; }

    public FixedWatchList Watches { get; }

    public BoardMirroring Mirroring { get; }

    public BoardReviewService Service { get; }

    public IReadOnlyList<IMcpTool> Tools { get; }

    public static McpSession Session => new(SessionId, Card, "Card one");

    /// <summary>A pack that declares the mirror action and nothing else.</summary>
    public static PackBinding MirrorPack() => new PackBinding.Loaded(new PackManifest(
        Path.GetTempPath(), "sample", null, [],
        [new PackAction(BoardMirroring.ActionName, Path.GetTempPath(), "sample-action", [], TimeSpan.FromSeconds(30))],
        [], [], []));

    /// <summary>A file's diff as read at the sample head commit: lines 38 to 46 of the new file, 40 to 43 added, one line removed.</summary>
    public static DiffFile SampleFile(DiffSet from = DiffSet.Committed)
    {
        const string diff = """
            diff --git a/src/sample/File.cs b/src/sample/File.cs
            --- a/src/sample/File.cs
            +++ b/src/sample/File.cs
            @@ -38,5 +38,9 @@ void Sample()
             line thirty-eight
             line thirty-nine
            -the line that was here
            +for (int index = 1; index < count; index++)
            +{
            +    Add(index);
            +}
             line forty-four
             line forty-five
             line forty-six
            """;

        return new DiffFile(Repo, from, new DiffFileEntry(File, null, DiffFileStatus.Modified, 4, 1, false),
            from == DiffSet.Committed ? Pr.Head : null, from == DiffSet.Committed ? null : new string('a', 64),
            DiffParser.ParseUnified(diff, 1000), null);
    }

    /// <summary>The diff lines of a file whose new-side numbers are in the range.</summary>
    public static IReadOnlyList<DiffLine> Lines(DiffFile file, int from, int to) =>
        [.. file.Body.Hunks.SelectMany(hunk => hunk.Lines).Where(line => line.NewLine >= from && line.NewLine <= to)];

    public Task<BoardThread> ThreadAsync(string comment = Ask, int from = 40, int to = 41, DiffFile? file = null, string? worktree = null)
    {
        DiffFile diff = file ?? SampleFile();

        return Service.CreateThreadAsync(Card, worktree ?? Path.Combine(Folder, "no-worktree"), Branch, diff, Lines(diff, from, to), comment, CancellationToken.None);
    }

    public BoardQueue Queue(string card) => BoardQueue.Of(Mailbox, card, Clock.UtcNow);

    public Task<BoardCardView> ViewAsync(bool withPositions = false) =>
        Service.ViewAsync(Card, Queue(Card), withPositions, CancellationToken.None);

    public IReadOnlyList<SessionMessage> Pending() => Mailbox.Pending(Card);

    /// <summary>Has the ledger hold a pull request from the card's branch, as an event source reports it.</summary>
    public Task ReportPullRequestAsync(string sourceBranch = "refs/heads/" + Branch, PullRequestStatus status = PullRequestStatus.Active) =>
        Feed.AcceptAsync(new EventLine.State(Pr.State(status: status, sourceBranch: sourceBranch)), CancellationToken.None);

    public IMcpTool Tool(string name) => Tools.Single(tool => tool.Name == name);

    public static Workstream Workstream(string workingDirectory) =>
        new(Card, "Card one", "#208DD7", false, workingDirectory, [], "Carry on.", 0, "Doing", false, false, false, null, [], null, Pr.T0);

    public void Dispose()
    {
        Service.Dispose();
        Feed.Dispose();
        Git.Dispose();
    }

    internal sealed class ScriptedRunner : IPackActionRunner
    {
        public PackActionResult Result { get; set; } = new PackActionResult.Ok("posted", "https://example.test/sample-org/sample-repo/pullrequest/123#thread-900");

        public List<(PackAction Action, string Payload)> Runs { get; } = [];

        public Task<PackActionResult> RunAsync(PackAction action, string jsonPayload, CancellationToken cancellationToken)
        {
            Runs.Add((action, jsonPayload));

            return Task.FromResult(Result);
        }
    }

    internal sealed class FixedWatchList(IReadOnlyList<CardWatch> cards) : ICardWatchList
    {
        public IReadOnlyList<CardWatch> Cards => cards;

        public CardWatch? Find(string cardKey) => cards.FirstOrDefault(card => string.Equals(card.Card, cardKey, StringComparison.OrdinalIgnoreCase));

        public Task RefreshAsync(IReadOnlyList<Workstream> boardCards, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> WatchAsync(string cardKey, string url, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<bool> UnwatchAsync(string cardKey, string url, CancellationToken cancellationToken) => Task.FromResult(false);
    }
}
