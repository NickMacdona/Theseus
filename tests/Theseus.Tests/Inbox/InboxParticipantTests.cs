using Theseus.App.Features.Inbox;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Inbox;
using Theseus.Core.Refresh;

namespace Theseus.Tests.Inbox;

[TestFixture]
public class InboxParticipantTests
{
    private InboxBed _bed = null!;
    private InboxPanelViewModel _panel = null!;
    private InboxDrawerSectionViewModel _drawer = null!;
    private InboxParticipant _participant = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new InboxBed();
        _panel = new InboxPanelViewModel(_bed.Service, new NoRefresh(), null);
        _drawer = new InboxDrawerSectionViewModel(_bed.Inbox);
        _participant = new InboxParticipant(_bed.Inbox, _panel, _drawer);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public void MinimumInterval_KeepsTheDiskFromBeingReadOnEveryRefresh() =>
        Assert.That(_participant.MinimumInterval, Is.GreaterThan(TimeSpan.Zero));

    [Test]
    public async Task Gather_ShowsOpenItemsOfEveryCardWithTheCardsTitle()
    {
        InboxItem first = await _bed.AskAsync("Which port?");
        _bed.Clock.Advance(TimeSpan.FromMinutes(1));
        InboxItem second = await _bed.StepAsync("Log in", InboxBed.OtherCard);

        await RefreshAsync(new RecordingSurface());

        Assert.That(_panel.Items.Select(row => (row.Id, row.CardTitle)), Is.EqualTo(new[]
        {
            (first.Id, "Card one"), (second.Id, "Card two"),
        }));
    }

    [Test]
    public async Task Gather_PutsABadgeOnACardWithOpenItemsAndClearsItFromOneWithout()
    {
        await _bed.AskAsync("Which port?");
        await _bed.AskAsync("Which host?");
        RecordingSurface surface = new();

        await RefreshAsync(surface);

        Assert.Multiple(() =>
        {
            Assert.That(surface.Set[InboxBed.Card].ViewModel, Is.EqualTo(new InboxBadge(2)));
            Assert.That(((InboxBadge)surface.Set[InboxBed.Card].ViewModel).Text, Is.EqualTo("2 waiting on you"));
            Assert.That(surface.Set[InboxBed.Card].Slot, Is.EqualTo(InboxParticipant.BadgeSlot));
            Assert.That(surface.Set.ContainsKey(InboxBed.OtherCard), Is.False);
            Assert.That(surface.Cleared, Is.EqualTo(new[] { (InboxBed.OtherCard, InboxParticipant.BadgeSlot) }));
        });
    }

    [Test]
    public void Badge_WithTheSameCountIsEqualSoTheCardIsNotRedrawn()
    {
        InboxBadge before = new(3);
        InboxBadge after = new(3);

        Assert.That(after, Is.EqualTo(before));
    }

    [Test]
    public async Task Gather_ShowsTheDrawersCardWithItsClosedItems()
    {
        InboxItem open = await _bed.AskAsync("Which port?");
        InboxItem answered = await _bed.AskAsync("Which host?");
        await _bed.Service.AnswerAsync(InboxBed.Card, answered.Id, "localhost", CancellationToken.None);
        await _drawer.ShowCardAsync(InboxBed.Card, CancellationToken.None);

        await RefreshAsync(new RecordingSurface());

        Assert.Multiple(() =>
        {
            Assert.That(_drawer.Open.Cast<InboxDrawerItem>().Select(item => item.Id), Is.EqualTo(new[] { open.Id }));
            Assert.That(_drawer.Closed.Cast<InboxDrawerItem>().Single().Outcome, Is.EqualTo("Answered: localhost"));
            Assert.That(_drawer.Open.Cast<InboxDrawerItem>().Single().Text, Is.EqualTo("Which port?"));
        });
    }

    [Test]
    public async Task Drawer_IgnoresItemsReadForACardItNoLongerShows()
    {
        await _bed.AskAsync("Which port?");
        await _drawer.ShowCardAsync(InboxBed.OtherCard, CancellationToken.None);

        _drawer.Show(InboxBed.Card, await _bed.Inbox.ListForCardAsync(InboxBed.Card, CancellationToken.None));

        Assert.That(_drawer.IsEmpty, Is.True);
    }

    private async Task RefreshAsync(IBoardSurface surface)
    {
        BoardSnapshot snapshot = new([Card(InboxBed.Card, "Card one"), Card(InboxBed.OtherCard, "Card two")], [], _bed.Clock.UtcNow);

        (await _participant.GatherAsync(snapshot, CancellationToken.None))(surface);
    }

    private static Workstream Card(string key, string title) =>
        new(key, title, "#208DD7", false, Path.GetTempPath(), [], "Carry on.", 0, "Doing", false, false, false, null, [], null,
            DateTimeOffset.UnixEpoch);

    private sealed class NoRefresh : IRefreshRequests
    {
        public void Request(string reason)
        {
        }
    }

    private sealed class RecordingSurface : IBoardSurface
    {
        public Dictionary<string, CardFacet> Set { get; } = [];

        public List<(string, string)> Cleared { get; } = [];

        public void SetFacet(string cardKey, CardFacet facet) => Set[cardKey] = facet;

        public void ClearFacet(string cardKey, string slot) => Cleared.Add((cardKey, slot));

        public void Notice(string text) => Assert.Fail($"No notice expected: {text}");
    }
}
