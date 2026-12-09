using System.Text.Json.Nodes;
using Theseus.Core.Cards;
using Theseus.Core.Events;
using Theseus.Core.Mailbox;
using Theseus.Core.Review;
using Theseus.Core.Transcripts;
using Theseus.Tests.Events;

namespace Theseus.Tests.Review;

/// <summary>
/// The review feature's core over a temp folder: real thread files, card files, card log and
/// mailbox, a settable clock, and synthetic threads. <see cref="Restart"/> builds it again over the
/// same folder, as the application does after a restart.
/// </summary>
internal sealed class ReviewRig : IDisposable
{
    public const string Card = "card-one";

    public const string OtherCard = "card-two";

    public const string SessionId = "5e5e5e5e-1111-4222-8333-444455556666";

    public const string OtherSessionId = "6f6f6f6f-1111-4222-8333-444455556666";

    public const string File = "src/sample/File.cs";

    public const string OwnerName = "Sample Owner";

    public const string ColleagueName = "Sample Colleague";

    private readonly bool _ownsFolder;

    /// <param name="ledger">The pull requests the ledger holds, which give a thread's address its identity. None by default.</param>
    public ReviewRig(
        ReviewDeliverFrom deliverFrom = ReviewDeliverFrom.Owner, string? folder = null, Pr.Clock? clock = null, PullRequestLedger? ledger = null)
    {
        _ownsFolder = folder is null;
        Folder = folder ?? Pr.TempFolder("review");
        Clock = clock ?? new Pr.Clock();
        DeliverFrom = deliverFrom;
        Kinds = new MessageKinds();

        foreach (MessageKindInfo kind in ReviewService.Kinds)
        {
            Kinds.Register(kind);
        }

        Data = new CardDataStore(CardsRoot);
        Log = new CardLog(CardsRoot);
        Mailbox = new FileSessionMailbox(Path.Combine(Folder, "mailbox"), Kinds);
        Store = new ReviewThreadStore(ReviewThreadStore.FolderIn(Folder));
        Ledger = new ReviewCardLedger(Data, session => session switch
        {
            SessionId => Card,
            OtherSessionId => OtherCard,
            _ => null,
        }, () => Clock.UtcNow, TimeSpan.FromHours(24), 4000);
        Service = new ReviewService(Store, Ledger, Mailbox, Kinds, Log, Clock, CardsRoot, deliverFrom, TimeSpan.FromDays(14),
            (url, _) => Task.FromResult(ledger?.FindByUrl(url)));
    }

    public string Folder { get; }

    public string CardsRoot => Path.Combine(Folder, "cards");

    public Pr.Clock Clock { get; }

    public ReviewDeliverFrom DeliverFrom { get; }

    public MessageKinds Kinds { get; }

    public CardDataStore Data { get; }

    public CardLog Log { get; }

    public FileSessionMailbox Mailbox { get; }

    public ReviewThreadStore Store { get; }

    public ReviewCardLedger Ledger { get; }

    public ReviewService Service { get; }

    public static PullRequestRef PullRequest(int id = 123, string url = Pr.Url, string title = Pr.Title) =>
        new(id, url, title, "refs/heads/feature/sample", "refs/heads/main");

    public static PullRequestThread Thread(
        int threadId = 456,
        PullRequestThreadStatus status = PullRequestThreadStatus.Open,
        PullRequestRef? pullRequest = null,
        params PullRequestComment[] comments) =>
        new(pullRequest ?? PullRequest(), threadId, status, File, 42, Pr.Head, comments);

    public static PullRequestComment Owner(int id, string text, int minute) =>
        new(id, OwnerName, true, Pr.T0.AddMinutes(minute), text);

    public static PullRequestComment Colleague(int id, string text, int minute) =>
        new(id, ColleagueName, false, Pr.T0.AddMinutes(minute), text);

    /// <summary>A transcript line holding one tool call with this input, as Claude Code writes it.</summary>
    public static TranscriptLine ToolLine(JsonObject input, DateTimeOffset at, string tool = "Bash") =>
        TranscriptLine.TryParse(new JsonObject
        {
            ["type"] = "assistant",
            ["uuid"] = Guid.NewGuid().ToString("D"),
            ["sessionId"] = SessionId,
            ["timestamp"] = at.ToString("O"),
            ["message"] = new JsonObject
            {
                ["role"] = "assistant",
                ["content"] = new JsonArray(new JsonObject
                {
                    ["type"] = "tool_use",
                    ["id"] = "toolu_" + Guid.NewGuid().ToString("N")[..12],
                    ["name"] = tool,
                    ["input"] = input,
                }),
            },
        }.ToJsonString())!;

    /// <summary>Has a session of the card make one tool call with this input at the current time.</summary>
    public void SessionSent(string sessionId, JsonObject input) =>
        Ledger.OnLines(new TranscriptSource(sessionId, null, Path.Combine(Folder, "transcript.jsonl")), [ToolLine(input, Clock.UtcNow)]);

    /// <summary>Tells the service which cards watch which pull request addresses, with no ledger records.</summary>
    public Task WatchAsync(params (string Card, string Url)[] watches) =>
        Service.UpdateWatchersAsync(
            [.. watches.GroupBy(watch => watch.Card).Select(group => new CardWatch(group.Key, null, [], [.. group.Select(watch => watch.Url)]))],
            [],
            [Card, OtherCard],
            CancellationToken.None);

    public Task WatchAsync() => WatchAsync((Card, Pr.Url));

    public Task SendAsync(PullRequestThread thread) => Service.AcceptAsync(thread, CancellationToken.None);

    public Task<int> DeliverAsync() => Service.DeliverAsync(CancellationToken.None);

    public IReadOnlyList<SessionMessage> Pending(string card = Card) => Mailbox.Pending(card);

    public IReadOnlySet<string> PendingIds(string card) => new HashSet<string>(Mailbox.Pending(card).Select(message => message.Id));

    public async Task<ReviewCardView> ViewAsync(string card = Card) =>
        (await Service.ViewsAsync([card], PendingIds, CancellationToken.None)).Single();

    public async Task<ReviewCommentView> CommentAsync(int id, string card = Card) =>
        (await ViewAsync(card)).PullRequests.SelectMany(pullRequest => pullRequest.Threads).SelectMany(thread => thread.Comments).Single(comment => comment.Id == id);

    public async Task<List<(string Kind, string Text, string? Reference)>> LogAsync(string card = Card)
    {
        List<(string Kind, string Text, string? Reference)> entries = [];

        await foreach (CardLogEntry entry in Log.ReadAsync(card, CancellationToken.None))
        {
            entries.Add((entry.Kind, entry.Text, entry.Reference));
        }

        return entries;
    }

    /// <summary>The same folder and clock, every object made again, as after the application restarted.</summary>
    public ReviewRig Restart() => new(DeliverFrom, Folder, Clock);

    public void Dispose()
    {
        Service.Dispose();

        if (_ownsFolder && Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }
}
