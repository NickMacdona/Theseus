using System.Collections.ObjectModel;
using Theseus.App.Features;
using Theseus.App.Features.Inbox;
using Theseus.Core.Cards;
using Theseus.Core.Features;
using Theseus.Core.Inbox;
using Theseus.Core.Refresh;
using Theseus.Tests.Features;
using Theseus.Tests.Views;

namespace Theseus.Tests.Inbox;

/// <summary>The toolbar count, the taskbar overlay and the notifications, wired by the Inbox module over a desktop that records.</summary>
[TestFixture]
[NonParallelizable]
public class InboxAttentionTests
{
    private static readonly DateTimeOffset Created = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task Toolbar_SaysHowManyItemsAreWaiting()
    {
        await using ShellFixture fixture = Started();

        string text = WpfHost.Run(() =>
        {
            Panel(fixture).Show(Items(2), key => key, Created);

            return Toolbar(fixture).Text;
        });

        Assert.That(text, Is.EqualTo("2 waiting on you"));
    }

    [Test]
    public async Task Toolbar_CountsAGuestsRowsAsTheInboxTabDoes()
    {
        await using ShellFixture fixture = Started();

        (int toolbar, string tab) = WpfHost.Run(() =>
        {
            Guest guest = new();
            fixture.Registry.Service<InboxGuests>().Add(guest);
            Panel(fixture).Show(Items(1), key => key, Created);
            guest.Rows.Add(new object());

            return (Toolbar(fixture).Count, Tab(fixture).Title);
        });

        Assert.Multiple(() =>
        {
            Assert.That(toolbar, Is.EqualTo(2));
            Assert.That(tab, Is.EqualTo("Inbox (2)"));
        });
    }

    [Test]
    public async Task Toolbar_IsHiddenWhenNothingIsWaiting()
    {
        await using ShellFixture fixture = Started();

        bool visible = WpfHost.Run(() =>
        {
            Panel(fixture).Show(Items(1), key => key, Created);
            Panel(fixture).Show([], key => key, Created);

            return Toolbar(fixture).IsVisible;
        });

        Assert.That(visible, Is.False);
    }

    [Test]
    public async Task Toolbar_OpenCommandOpensTheSideAreaOnTheInbox()
    {
        await using ShellFixture fixture = Started();

        (bool open, PanelRegistration? selected, PanelRegistration tab) = WpfHost.Run(() =>
        {
            fixture.Shell.IsSessionsPanelOpen = false;
            Toolbar(fixture).OpenCommand.Execute(null);

            return (fixture.Shell.IsSessionsPanelOpen, fixture.Shell.Regions.SidePanels.Selected, Tab(fixture));
        });

        Assert.Multiple(() =>
        {
            Assert.That(open, Is.True);
            Assert.That(selected, Is.SameAs(tab));
        });
    }

    [TestCase(0, null)]
    [TestCase(1, "1")]
    [TestCase(9, "9")]
    [TestCase(12, "9+")]
    public async Task Taskbar_OverlayFollowsTheCount(int count, string? expected)
    {
        await using ShellFixture fixture = Started();

        WpfHost.Run(() =>
        {
            Panel(fixture).Show(Items(3), key => key, Created);
            Panel(fixture).Show(Items(count), key => key, Created);
        });

        Assert.That(fixture.Desktop.Overlays[^1], Is.EqualTo(expected));
    }

    [Test]
    public async Task Tray_TooltipCountFollowsTheCount()
    {
        await using ShellFixture fixture = Started();

        WpfHost.Run(() => Panel(fixture).Show(Items(4), key => key, Created));

        Assert.That(fixture.Desktop.Notifier!.Counts[^1], Is.EqualTo(4));
    }

    [Test]
    public async Task NotificationClick_BringsTheWindowToTheFrontAndOpensTheInbox()
    {
        await using ShellFixture fixture = Started();

        (bool open, bool inboxSelected) = WpfHost.Run(() =>
        {
            fixture.Shell.IsSessionsPanelOpen = false;
            fixture.Desktop.Notifier!.Click();

            return (fixture.Shell.IsSessionsPanelOpen, ReferenceEquals(fixture.Shell.Regions.SidePanels.Selected, Tab(fixture)));
        });

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Desktop.BroughtToFront, Is.EqualTo(1));
            Assert.That(open, Is.True);
            Assert.That(inboxSelected, Is.True);
        });
    }

    [Test]
    public async Task Notifications_OffStartsNoNotificationAreaIcon()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        await fixture.Registry.Service<IFeatureSettings>()
            .WriteAsync(InboxSettings.FeatureName, new InboxSettings { Notifications = false }, CancellationToken.None);

        WpfHost.Run(() => fixture.Run(new InboxModule()));

        Assert.That(fixture.Desktop.Notifier, Is.Null);
    }

    [Test]
    public async Task Notifications_OffStillShowsTheTaskbarAndToolbarCounts()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        await fixture.Registry.Service<IFeatureSettings>()
            .WriteAsync(InboxSettings.FeatureName, new InboxSettings { Notifications = false }, CancellationToken.None);
        WpfHost.Run(() => fixture.Run(new InboxModule()));

        string text = WpfHost.Run(() =>
        {
            Panel(fixture).Show(Items(2), key => key, Created);

            return Toolbar(fixture).Text;
        });

        Assert.Multiple(() =>
        {
            Assert.That(text, Is.EqualTo("2 waiting on you"));
            Assert.That(fixture.Desktop.Overlays[^1], Is.EqualTo("2"));
        });
    }

    [Test]
    public async Task ModuleStop_RemovesTheNotificationAreaIcon()
    {
        RecordingNotifier notifier;

        await using (ShellFixture fixture = Started())
        {
            notifier = fixture.Desktop.Notifier!;
        }

        Assert.That(notifier.Disposed, Is.True);
    }

    [Test]
    public async Task Refresh_AnnouncesAQuestionRaisedOnACard()
    {
        await using ShellFixture fixture = Started().WithCard("card-one", "Card one");
        await AskAsync(fixture, "Which port should the stack use?");

        await RefreshAsync(fixture);

        Assert.That(fixture.Desktop.Notifier!.Shown,
            Is.EqualTo(new[] { new OwnerNotice("Question from Card one", "Which port should the stack use?") }));
    }

    [Test]
    public async Task Refresh_AnnouncesAGuestsWaitingThing()
    {
        await using ShellFixture fixture = Started();
        WpfHost.Run(() => fixture.Registry.Service<InboxGuests>().Add(new Guest(
            WaitingItem.ForProposal("card-one", "P1", Created, "Card one", "Split the importer"))));

        await RefreshAsync(fixture);

        Assert.That(fixture.Desktop.Notifier!.Shown.Single().Body, Is.EqualTo("Proposes a card: Split the importer"));
    }

    [Test]
    public async Task Refresh_ShowsNothingWhileTheOwnerHasTheInboxOpenInTheActiveWindow()
    {
        await using ShellFixture fixture = Started().WithCard("card-one", "Card one");
        await AskAsync(fixture, "Which port should the stack use?");
        fixture.Desktop.IsWindowActive = true;
        WpfHost.Run(() => Toolbar(fixture).OpenCommand.Execute(null));

        await RefreshAsync(fixture);

        Assert.That(fixture.Desktop.Notifier!.Shown, Is.Empty);
    }

    [Test]
    public async Task Refresh_AnnouncesWhileTheInboxIsOpenButTheWindowIsNotActive()
    {
        await using ShellFixture fixture = Started().WithCard("card-one", "Card one");
        await AskAsync(fixture, "Which port should the stack use?");
        WpfHost.Run(() => Toolbar(fixture).OpenCommand.Execute(null));

        await RefreshAsync(fixture);

        Assert.That(fixture.Desktop.Notifier!.Shown, Has.Count.EqualTo(1));
    }

    [Test]
    public void GuestRead_CountsItsWaitingThingsByCard()
    {
        InboxGuestRead read = new([
            WaitingItem.ForProposal("card-one", "P1", Created, "Card one", "One"),
            WaitingItem.ForProposal("CARD-ONE", "P2", Created, "Card one", "Two"),
            WaitingItem.ForProposal("card-two", "P3", Created, "Card two", "Three"),
        ], () => { });

        Assert.That(read.WaitingByCard, Is.EqualTo(new Dictionary<string, int> { ["card-one"] = 2, ["card-two"] = 1 }));
    }

    private static ShellFixture Started() => WpfHost.Run(() =>
    {
        ShellFixture fixture = new();
        fixture.Run(new InboxModule());

        return fixture;
    });

    private static InboxPanelViewModel Panel(ShellFixture fixture) => (InboxPanelViewModel)Tab(fixture).ViewModel;

    private static PanelRegistration Tab(ShellFixture fixture) =>
        fixture.Shell.Regions.SidePanels.Panels.Single(registration => registration.ViewModel is InboxPanelViewModel);

    private static WaitingOnYouViewModel Toolbar(ShellFixture fixture) => (WaitingOnYouViewModel)fixture.Shell.WaitingOnYou!;

    private static IReadOnlyList<InboxItem> Items(int count) =>
    [
        .. Enumerable.Range(1, count).Select(index => new InboxItem($"q{index}", "card-one", "session-1",
            InboxItemKind.Question, $"Question {index}?", [], Created, InboxItemState.Open, 1, Created, null, null, null)),
    ];

    private static Task AskAsync(ShellFixture fixture, string question) =>
        new CardInbox(new CardDataStore(fixture.Paths.CardsRoot)).AddAsync(
            new InboxRequest("card-one", "session-1", InboxItemKind.Question, question, [], Created), CancellationToken.None);

    private static async Task RefreshAsync(ShellFixture fixture)
    {
        IRefreshParticipant participant = fixture.Registry.Contributions<IRefreshParticipant>().OfType<InboxParticipant>().Single();
        WpfHost.Run(fixture.Shell.Refresh);
        BoardSnapshot snapshot = WpfHost.Run(() => new BoardSnapshot(
            [.. fixture.Board.Cards.Select(card => card.Workstream)], [], Created));
        Action<IBoardSurface> apply = await participant.GatherAsync(snapshot, CancellationToken.None);

        WpfHost.Run(() => apply(new BoardSurface(fixture.Facets, fixture.Presenter, _ => { })));
    }

    private sealed class Guest(params WaitingItem[] waiting) : IInboxGuest
    {
        public ObservableCollection<object> Rows { get; } = [];

        public Task<InboxGuestRead> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken) =>
            Task.FromResult(new InboxGuestRead(waiting, () => { }));
    }
}
