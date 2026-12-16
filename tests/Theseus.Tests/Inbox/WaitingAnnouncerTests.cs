using Theseus.Core.Inbox;

namespace Theseus.Tests.Inbox;

[TestFixture]
public class WaitingAnnouncerTests
{
    private static readonly DateTimeOffset Start = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    private string _root = null!;
    private string _path = null!;
    private Notices _notices = null!;
    private DateTimeOffset _now;
    private bool _looking;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-announcer-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _path = Path.Combine(_root, "inbox-announced.json");
        _notices = new Notices();
        _now = Start;
        _looking = false;
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    public async Task Announce_ShowsAnItemTheFirstTimeItIsSeen()
    {
        await AnnounceAsync(Announcer(), Question("q1", "Which port?"));

        Assert.That(_notices.Shown, Is.EqualTo(new[] { new OwnerNotice("Question from Card one", "Which port?") }));
    }

    [Test]
    public async Task Announce_DoesNotShowAnItemAgainOnTheNextRefresh()
    {
        WaitingAnnouncer announcer = Announcer();
        await AnnounceAsync(announcer, Question("q1", "Which port?"));

        await AnnounceAsync(announcer, Question("q1", "Which port?"));

        Assert.That(_notices.Shown, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Announce_DoesNotShowAnItemAgainAfterARestart()
    {
        await AnnounceAsync(Announcer(), Question("q1", "Which port?"));

        await AnnounceAsync(Announcer(), Question("q1", "Which port?"));

        Assert.That(_notices.Shown, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Announce_ShowsOnlyTheNewItemBesideOneAlreadyAnnounced()
    {
        WaitingAnnouncer announcer = Announcer();
        await AnnounceAsync(announcer, Question("q1", "Which port?"));

        await AnnounceAsync(announcer, Question("q1", "Which port?"), Step("s1", "Sign in to the portal"));

        Assert.That(_notices.Shown.Select(notice => notice.Body), Is.EqualTo(new[] { "Which port?", "Sign in to the portal" }));
    }

    [Test]
    public async Task Announce_ShowsANewItemRaisedAfterAnEarlierOneWasAnswered()
    {
        WaitingAnnouncer announcer = Announcer();
        await AnnounceAsync(announcer, Question("q1", "Which port?"));
        await AnnounceAsync(announcer);

        await AnnounceAsync(announcer, Question("q2", "Which port?"));

        Assert.That(_notices.Shown, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Announce_ShowsOneNotificationGivingTheCountWhenMoreThanThreeAreNew()
    {
        await AnnounceAsync(Announcer(),
            Question("q1", "One?"), Question("q2", "Two?"), Step("s1", "Three"), Proposal("p1", "Four"));

        Assert.That(_notices.Shown, Is.EqualTo(new[] { new OwnerNotice("Theseus inbox", "4 items are waiting on you.") }));
    }

    [Test]
    public async Task Announce_ShowsThreeNewItemsOneByOne()
    {
        await AnnounceAsync(Announcer(), Question("q1", "One?"), Question("q2", "Two?"), Step("s1", "Three"));

        Assert.That(_notices.Shown, Has.Count.EqualTo(3));
    }

    [Test]
    public async Task Announce_ShowsNothingWhileTheOwnerIsLookingAtTheInbox()
    {
        _looking = true;

        await AnnounceAsync(Announcer(), Question("q1", "Which port?"));

        Assert.That(_notices.Shown, Is.Empty);
    }

    [Test]
    public async Task Announce_DoesNotShowLaterAnItemFirstSeenWhileTheOwnerWasLooking()
    {
        WaitingAnnouncer announcer = Announcer();
        _looking = true;
        await AnnounceAsync(announcer, Question("q1", "Which port?"));
        _looking = false;

        await AnnounceAsync(announcer, Question("q1", "Which port?"));

        Assert.That(_notices.Shown, Is.Empty);
    }

    [Test]
    public async Task Announce_WithNotificationsOffStillRecordsItemsSoTurningThemOnDoesNotFlood()
    {
        await AnnounceAsync(new WaitingAnnouncer(_path, null, () => _looking, () => _now), Question("q1", "Which port?"));

        await AnnounceAsync(Announcer(), Question("q1", "Which port?"));

        Assert.That(_notices.Shown, Is.Empty);
    }

    [Test]
    public async Task Announce_ForgetsAnItemNoLongerWaitingOnceItIsOlderThanTheRetention()
    {
        WaitingAnnouncer announcer = Announcer();
        await AnnounceAsync(announcer, Question("q1", "Which port?"));
        _now = Start + WaitingAnnouncer.Retention + TimeSpan.FromMinutes(1);

        await AnnounceAsync(announcer, Question("q2", "Which host?"));

        Assert.That(await File.ReadAllTextAsync(_path), Does.Not.Contain("/Q1/").And.Contain("/Q2/"));
    }

    [Test]
    public async Task Announce_KeepsAnItemStillWaitingWhateverItsAge()
    {
        WaitingAnnouncer announcer = Announcer();
        await AnnounceAsync(announcer, Question("q1", "Which port?"));
        _now = Start + WaitingAnnouncer.Retention + TimeSpan.FromDays(1);
        await AnnounceAsync(announcer, Question("q1", "Which port?"), Question("q2", "Which host?"));

        await AnnounceAsync(Announcer(), Question("q1", "Which port?"));

        Assert.That(_notices.Shown, Has.Count.EqualTo(2));
    }

    [Test]
    public void Announce_RefusesAFileThatDoesNotListTheAnnouncedItems()
    {
        File.WriteAllText(_path, "{}");

        Assert.That(async () => await AnnounceAsync(Announcer(), Question("q1", "Which port?")),
            Throws.InstanceOf<InvalidDataException>().With.Message.Contains(_path));
    }

    private WaitingAnnouncer Announcer() => new(_path, _notices, () => _looking, () => _now);

    private static async Task AnnounceAsync(WaitingAnnouncer announcer, params WaitingItem[] items) =>
        (await announcer.AnnounceAsync(items, CancellationToken.None))();

    private static WaitingItem Question(string id, string text) =>
        WaitingItem.From(Item(id, InboxItemKind.Question, text), "Card one");

    private static WaitingItem Step(string id, string text) =>
        WaitingItem.From(Item(id, InboxItemKind.Step, text), "Card one");

    private static WaitingItem Proposal(string id, string title) =>
        WaitingItem.ForProposal("card-one", id, Start, "Card one", title);

    private static InboxItem Item(string id, InboxItemKind kind, string text) =>
        new(id, "card-one", "session-1", kind, text, [], Start, InboxItemState.Open, 1, Start, null, null, null);

    private sealed class Notices : IOwnerNotifier
    {
        public List<OwnerNotice> Shown { get; } = [];

        public void Show(OwnerNotice notice) => Shown.Add(notice);
    }
}
