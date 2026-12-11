using Theseus.Core.Events;

namespace Theseus.Tests.Events;

[TestFixture]
public class PullRequestFeedTests
{
    private string _folder = null!;
    private string _path = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Pr.TempFolder("feed");
        _path = Path.Combine(_folder, "events", "pull-requests.json");
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [Test]
    public async Task AcceptAsync_HandsEachFactToEverySubscriberOnce()
    {
        using PullRequestFeed feed = Feed();
        List<string> first = [];
        List<string> second = [];
        feed.Subscribe((fact, _) => Record(first, fact));
        feed.Subscribe((fact, _) => Record(second, fact));

        await AcceptAsync(feed, Pr.State());
        await AcceptAsync(feed, Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 1));
        await AcceptAsync(feed, Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 2));

        Assert.That(first, Is.EqualTo(new[] { "Merged" }));
        Assert.That(second, Is.EqualTo(new[] { "Merged" }));
    }

    [Test]
    public async Task AcceptAsync_WritesTheLedgerOnlyWhenAStateChangedSomething()
    {
        using PullRequestFeed feed = Feed();
        int changes = 0;
        feed.Changed += () => changes++;

        await AcceptAsync(feed, Pr.State());
        Assert.That(File.Exists(_path), Is.True);
        File.Delete(_path);

        await AcceptAsync(feed, Pr.State(minute: 1));
        await AcceptAsync(feed, Pr.State(minute: 2));

        Assert.That(File.Exists(_path), Is.False, "a repeated state must not touch the disk");
        Assert.That(changes, Is.EqualTo(1));

        await AcceptAsync(feed, Pr.State(open: 1, minute: 3));

        Assert.That(File.Exists(_path), Is.True);
        Assert.That(changes, Is.EqualTo(2));
    }

    [Test]
    public async Task AcceptAsync_ANewFeedOverTheSameFileAnnouncesNothingItsPredecessorAnnounced()
    {
        List<string> facts = [];

        using (PullRequestFeed before = Feed())
        {
            before.Subscribe((fact, _) => Record(facts, fact));
            await AcceptAsync(before, Pr.State());
            await AcceptAsync(before, Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 1));
        }

        using PullRequestFeed after = Feed();
        after.Subscribe((fact, _) => Record(facts, fact));
        await AcceptAsync(after, Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 2));

        Assert.That(facts, Is.EqualTo(new[] { "Merged" }));
        Assert.That((await after.FindAsync(Pr.Url, CancellationToken.None))!.StatusChangedUtc, Is.EqualTo(Pr.T0.AddMinutes(1)));
    }

    [Test]
    public async Task AcceptAsync_ANewFeedAnnouncesWhatChangedWhileNothingWasRunning()
    {
        List<string> facts = [];

        using (PullRequestFeed before = Feed())
        {
            await AcceptAsync(before, Pr.State());
        }

        using PullRequestFeed after = Feed();
        after.Subscribe((fact, _) => Record(facts, fact));
        await AcceptAsync(after, Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 600));

        Assert.That(facts, Is.EqualTo(new[] { "Merged" }));
    }

    [Test]
    public async Task AcceptAsync_LeavesTheLedgerAsItWasWhenASubscriberThrowsSoTheFactComesAgain()
    {
        using PullRequestFeed feed = Feed();
        List<string> healthy = [];
        bool failing = true;
        feed.Subscribe((fact, _) => failing ? throw new IOException("the mailbox is unavailable") : Task.CompletedTask);
        feed.Subscribe((fact, _) => Record(healthy, fact));
        await AcceptAsync(feed, Pr.State());
        PullRequestState merged = Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, minute: 1);

        IOException thrown = Assert.ThrowsAsync<IOException>(() => AcceptAsync(feed, merged))!;
        PullRequestRecord held = (await feed.FindAsync(Pr.Url, CancellationToken.None))!;
        failing = false;
        await AcceptAsync(feed, merged with { AtUtc = Pr.T0.AddMinutes(2) });

        Assert.Multiple(() =>
        {
            Assert.That(thrown.Message, Is.EqualTo("the mailbox is unavailable"));
            Assert.That(held.State.Status, Is.EqualTo(PullRequestStatus.Active));
            Assert.That(healthy, Is.EqualTo(new[] { "Merged", "Merged" }),
                "every subscriber is handed the fact again, which is why each keys what it does on the fact's DedupeKey");
        });
    }

    [Test]
    public async Task AcceptAsync_PassesEveryThreadOnHoweverOftenItIsSent()
    {
        using PullRequestFeed feed = Feed();
        List<int> threads = [];
        using IDisposable subscription = feed.SubscribeThreads((thread, _) =>
        {
            threads.Add(thread.ThreadId);

            return Task.CompletedTask;
        });
        EventLine.Thread line = new(new PullRequestThread(Pr.State().PullRequest, 7, PullRequestThreadStatus.Open, null, null, null, []));

        await feed.AcceptAsync(line, CancellationToken.None);
        await feed.AcceptAsync(line, CancellationToken.None);
        subscription.Dispose();
        await feed.AcceptAsync(line, CancellationToken.None);

        Assert.That(threads, Is.EqualTo(new[] { 7, 7 }));
        Assert.That(File.Exists(_path), Is.False, "a thread is not kept in the ledger");
    }

    [Test]
    public async Task RecordsAsync_IsEmptyBeforeAnythingWasSeenAndWritesNothing()
    {
        using PullRequestFeed feed = Feed();

        Assert.That(await feed.RecordsAsync(CancellationToken.None), Is.Empty);
        Assert.That(await feed.FindAsync(Pr.Url, CancellationToken.None), Is.Null);
        Assert.That(Directory.Exists(Path.GetDirectoryName(_path)), Is.False);
    }

    [Test]
    public void RecordsAsync_FailsNamingTheFileWhenTheLedgerCannotBeRead()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, "{ not a ledger");
        using PullRequestFeed feed = Feed();

        InvalidDataException thrown = Assert.ThrowsAsync<InvalidDataException>(() => feed.RecordsAsync(CancellationToken.None))!;

        Assert.That(thrown.Message, Does.Contain(_path));
    }

    [Test]
    public void RecordsAsync_FailsNamingTheVersionWhenTheLedgerIsFromAnotherSchema()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, """{"schemaVersion":7,"pullRequests":[]}""");
        using PullRequestFeed feed = Feed();

        InvalidDataException thrown = Assert.ThrowsAsync<InvalidDataException>(() => feed.RecordsAsync(CancellationToken.None))!;

        Assert.That(thrown.Message, Does.Contain("schemaVersion 7").And.Contain($"version {PullRequestLedgerFile.SchemaVersion}"));
    }

    [Test]
    public void RecordsAsync_RefusesALedgerOfTheFirstSchemaNamingTheFile()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, """{"schemaVersion":1,"pullRequests":[]}""");
        using PullRequestFeed feed = Feed();

        InvalidDataException thrown = Assert.ThrowsAsync<InvalidDataException>(() => feed.RecordsAsync(CancellationToken.None))!;

        Assert.That(thrown.Message, Does.Contain(_path).And.Contain("schemaVersion 1"));
    }

    private PullRequestFeed Feed() => new(new PullRequestLedgerFile(_path), new Pr.Clock());

    private static Task AcceptAsync(PullRequestFeed feed, PullRequestState state) =>
        feed.AcceptAsync(new EventLine.State(state), CancellationToken.None);

    private static Task Record(List<string> facts, PullRequestFact fact)
    {
        facts.Add(fact.Kind.ToString());

        return Task.CompletedTask;
    }
}
