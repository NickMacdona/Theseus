using System.Windows;
using System.Windows.Controls;
using Theseus.App.Features.Events;
using Theseus.App.Features.Links;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Events;
using Theseus.Core.Features;
using Theseus.Core.Links;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Tests.Events;
using Theseus.Tests.Features;
using Theseus.Tests.Notes;
using Theseus.Tests.Pack;
using Theseus.Tests.Views;
using static Theseus.Tests.Links.LinkFixture;

namespace Theseus.Tests.Links;

/// <summary>
/// The feature's templates, loaded on the shared STA host and laid out without being shown; what
/// the module registers; and what its refresh participant and drawer section show and do.
/// </summary>
[TestFixture]
[NonParallelizable]
public class LinksViewTests
{
    private LinkFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new LinkFixture();

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public void LinksResources_HasATemplateForEveryViewModelTheFeatureShows()
    {
        WpfHost.Run(() =>
        {
            LinksResources dictionary = new();

            foreach (Type shown in new[]
                     {
                         typeof(BlockedByBadge), typeof(ReadyBadge), typeof(BlocksBadge), typeof(LinkRow), typeof(LinksSectionViewModel),
                     })
            {
                Assert.That(dictionary[new DataTemplateKey(shown)], Is.InstanceOf<DataTemplate>(), shown.Name);
            }
        });
    }

    [Test]
    public void Badges_DrawTheirWordsWithAnAbandonedBlockerUnlikeAPlainOne()
    {
        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();

            FrameworkElement plain = Draw(new BlockedByBadge(2, false, "Blocked by two cards"));
            FrameworkElement abandoned = Draw(new BlockedByBadge(1, true, "Blocked by a pull request"));

            Assert.Multiple(() =>
            {
                Assert.That(WpfHost.VisibleText(plain), Is.EqualTo(new[] { "blocked by 2" }));
                Assert.That(WpfHost.VisibleText(abandoned), Is.EqualTo(new[] { "blocked by 1, blocker abandoned" }));
                Assert.That(WpfHost.VisibleText(Draw(new ReadyBadge("cleared"))), Is.EqualTo(new[] { "ready" }));
                Assert.That(WpfHost.VisibleText(Draw(new BlocksBadge(3, "three"))), Is.EqualTo(new[] { "blocks 3" }));
                Assert.That(WpfHost.Descendants<TextBlock>(abandoned).Single().FontWeight,
                    Is.Not.EqualTo(WpfHost.Descendants<TextBlock>(plain).Single().FontWeight));
                Assert.That(WpfHost.Descendants<Border>(abandoned).First().BorderThickness,
                    Is.Not.EqualTo(WpfHost.Descendants<Border>(plain).First().BorderThickness));
                Assert.That(errors, Is.Empty);
            });
        });
    }

    [Test]
    public async Task Section_DrawsWhatBlocksTheCardWhatItBlocksAndWhatClearedWithTheNoteWithoutAPack()
    {
        _fixture.Watch(B, Pr.Url);
        await _fixture.Feed.PlayAsync(Pr.State());
        await _fixture.LinkAsync(W, CardBlocker(B), reason: "needs the schema");
        BlockLink cleared = (await _fixture.LinkAsync(W, LinkBlocker.PullRequest(Pr.Url), session: null)).Link!;
        await _fixture.Book.ClearAsync(cleared.Id, LinkActor.Owner, CancellationToken.None);
        await _fixture.LinkAsync(C, CardBlocker(W));
        LinkSnapshot snapshot = await _fixture.Book.SnapshotAsync(CancellationToken.None);

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();
            LinksSectionViewModel section = Section(automatic: false);

            section.Follow(W);
            section.Show(W,
                [.. snapshot.OpenOn(W).Select(view => LinkRow.Blocker(view, TimeZoneInfo.Utc))],
                [.. snapshot.Blocks(W).Select(view => LinkRow.Blocked(view, TimeZoneInfo.Utc))],
                [.. snapshot.ClosedOn(W, DateTimeOffset.MinValue).Select(view => LinkRow.Blocker(view, TimeZoneInfo.Utc))],
                [new LinkCardChoice(W, "Waiting work"), new LinkCardChoice(B, "Blocking work")]);

            List<string> shown = [.. WpfHost.VisibleText(Draw(section, 480, 900))];

            Assert.Multiple(() =>
            {
                Assert.That(shown[0], Is.EqualTo(LinksSectionViewModel.NoAutomaticClearing));
                Assert.That(shown, Does.Contain("Blocked by card \"Blocking work\" (card-b)"));
                Assert.That(shown, Has.Some.StartWith("Pull request 123 \"Add the thing\" in repo sample-repo: active\nReason: needs the schema\nMade by session "));
                Assert.That(shown, Does.Contain("Blocks card \"Third work\" (card-c)"));
                Assert.That(shown, Does.Contain("Recently closed"));
                Assert.That(shown, Has.Some.StartWith("Cleared on 2 Jan 09:00: cleared by the owner."));
                Assert.That(shown.Count(text => text == "Clear"), Is.EqualTo(2), "an open link on either side can be cleared");
                Assert.That(section.Cards, Is.EqualTo(new[] { new LinkCardChoice(B, "Blocking work") }), "the card on show is not offered as its own blocker");
                Assert.That(errors, Is.Empty);
            });
        });
    }

    [Test]
    public async Task Section_AddsAPullRequestBlockerForTheCardOnShowAndShowsARefusalInline()
    {
        LinksSectionViewModel section = Section(automatic: true);
        section.Follow(W);

        section.PullRequestText = "no such card";
        await section.AddCommand.ExecuteAsync(null);
        string refusal = section.Failure;

        section.PullRequestText = Pr.Url;
        section.ReasonText = "waits for the merge";
        await section.AddCommand.ExecuteAsync(null);

        BlockLink link = (await _fixture.Book.SnapshotAsync(CancellationToken.None)).OpenOn(W).Single().Link;

        Assert.Multiple(() =>
        {
            Assert.That(refusal, Does.StartWith("No card has the key or title 'no such card'."));
            Assert.That(section.HasFailure, Is.False);
            Assert.That((link.Blocker, link.Reason, link.MadeBySession, link.CardTitle),
                Is.EqualTo((LinkBlocker.PullRequest(Pr.Url), "waits for the merge", (string?)null, "Waiting work")));
            Assert.That((section.PullRequestText, section.ReasonText, section.IsBusy), Is.EqualTo((string.Empty, string.Empty, false)));
            Assert.That(section.HasNote, Is.False);
        });
    }

    [Test]
    public async Task Section_ClearsAndWithdrawsAsTheOwner()
    {
        BlockLink first = (await _fixture.LinkAsync(W, CardBlocker(B))).Link!;
        BlockLink second = (await _fixture.LinkAsync(W, CardBlocker(C))).Link!;
        LinksSectionViewModel section = Section(automatic: true);
        section.Follow(W);

        await section.ClearCommand.ExecuteAsync(first.Id);
        await section.WithdrawCommand.ExecuteAsync(second.Id);
        await section.WithdrawCommand.ExecuteAsync(second.Id);

        Assert.That((await _fixture.LinkOfAsync(first.Id)).State, Is.EqualTo(LinkState.Cleared));
        Assert.That((await _fixture.LinkOfAsync(second.Id)).State, Is.EqualTo(LinkState.Withdrawn));
        Assert.That(section.Failure, Is.EqualTo($"Link {second.Id} is already withdrawn."));
    }

    [Test]
    public async Task Register_WithNoPackOffersTheToolsKindsSectionAndParticipant()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());

        WpfHost.Run(() => fixture.Registry.Run([new EventsModule(), new LinksModule()]));

        DrawerSectionRegistration section = fixture.Registry.Contributions<DrawerSectionRegistration>().Single();

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Registry.Contributions<IMcpTool>().Select(tool => tool.Name), Is.EqualTo(new[] { "block_on", "unblock", "blockers" }));
            Assert.That(fixture.Registry.Contributions<MessageKindInfo>(), Is.EqualTo(LinkBook.Kinds));
            Assert.That(LinkBook.Kinds.Single(kind => kind.Kind == LinkBook.ClearedKind),
                Is.EqualTo(new MessageKindInfo(LinkBook.ClearedKind, MessageUrgency.Interrupt, DeliverMidTurn: true)));
            Assert.That(fixture.Registry.Contributions<IRefreshParticipant>().Select(participant => (participant.Name, participant.MinimumInterval)),
                Is.EqualTo(new[] { ("links", TimeSpan.FromSeconds(3)) }));
            Assert.That(section.Title, Is.EqualTo("Links"));
            Assert.That(((LinksSectionViewModel)section.ViewModel).Note, Is.EqualTo(LinksSectionViewModel.NoAutomaticClearing));
            Assert.That(fixture.Registry.Contributions<ResourceDictionary>().Single(), Is.InstanceOf<LinksResources>());
        });
    }

    [Test]
    public async Task Register_WithAPackThatHasEventSourcesSaysNothingAboutClearingByHand()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture(PackLoader.Load(TestPacks.Folder("events"))));

        WpfHost.Run(() => fixture.Registry.Run([new EventsModule(), new LinksModule()]));

        LinksSectionViewModel section = fixture.Registry.Contributions<DrawerSectionRegistration>()
            .Select(registration => registration.ViewModel).OfType<LinksSectionViewModel>().Single();

        Assert.That(section.HasNote, Is.False);
    }

    [Test]
    public async Task GatherAsync_SetsEachCardsBadgesFillsTheSectionAndSetsEqualBadgesWhenNothingChanged()
    {
        await _fixture.Feed.PlayAsync(Pr.State());
        await _fixture.LinkAsync(W, CardBlocker(B));
        await _fixture.LinkAsync(C, LinkBlocker.PullRequest(Pr.Url));
        await _fixture.Feed.PlayAsync(Merged());

        LinksSectionViewModel section = Section(automatic: true);
        section.Follow(W);
        LinksParticipant participant = new(_fixture.Book, new BoardWatchList(_fixture.Data, _ => []), _fixture.Mailbox, section, TimeZoneInfo.Utc);
        BoardSnapshot snapshot = new(
            [NoteFixtures.Workstream(W, "Waiting work"), NoteFixtures.Workstream(B, "Blocking work"), NoteFixtures.Workstream(C, "Third work")],
            [], Pr.T0);
        RecordingSurface first = new();
        RecordingSurface second = new();

        (await participant.GatherAsync(snapshot, CancellationToken.None))(first);
        (await participant.GatherAsync(snapshot, CancellationToken.None))(second);

        Assert.Multiple(() =>
        {
            Assert.That(first.Facet(W, LinkBadges.BlockedSlot), Is.EqualTo(new BlockedByBadge(1, false, "Blocked by card \"Blocking work\" (card-b)")));
            Assert.That(first.Facet(B, LinkBadges.BlocksSlot), Is.InstanceOf<BlocksBadge>());
            Assert.That(first.Facet(C, LinkBadges.ReadySlot), Is.InstanceOf<ReadyBadge>());
            Assert.That(first.Facet(C, LinkBadges.BlockedSlot), Is.Null);
            Assert.That(first.Cleared, Does.Contain((C, LinkBadges.BlockedSlot)));
            Assert.That(second.Facets, Is.EqualTo(first.Facets), "an unchanged board sets equal facets, which the board does not redraw");
            Assert.That(section.Blockers.OfType<LinkRow>().Select(row => row.Heading), Is.EqualTo(new[] { "Blocked by card \"Blocking work\" (card-b)" }));
            Assert.That(section.Cards.Select(card => card.Key), Is.EqualTo(new[] { B, C }));
        });
    }

    private LinksSectionViewModel Section(bool automatic) =>
        new(_fixture.Book,
            new NoteFixtures.FixedDirectory(
                NoteFixtures.Card(W, Title(W)), NoteFixtures.Card(B, Title(B)), NoteFixtures.Card(C, Title(C))),
            new NoteFixtures.RecordingRefresh(), automatic);

    private static IDisposable Templates()
    {
        LinksResources dictionary = new();

        Application.Current.Resources.MergedDictionaries.Add(dictionary);

        return new Removal(dictionary);
    }

    private static FrameworkElement Draw(object viewModel, double width = 400, double height = 60)
    {
        ContentControl host = new() { Content = viewModel };

        WpfHost.Layout(host, width, height);

        return host;
    }

    private sealed class Removal(ResourceDictionary dictionary) : IDisposable
    {
        public void Dispose() => Application.Current.Resources.MergedDictionaries.Remove(dictionary);
    }

    private sealed class RecordingSurface : IBoardSurface
    {
        public Dictionary<(string Card, string Slot), CardFacet> Facets { get; } = [];

        public List<(string Card, string Slot)> Cleared { get; } = [];

        public object? Facet(string card, string slot) => Facets.TryGetValue((card, slot), out CardFacet? facet) ? facet.ViewModel : null;

        public void SetFacet(string cardKey, CardFacet facet) => Facets[(cardKey, facet.Slot)] = facet;

        public void ClearFacet(string cardKey, string slot) => Cleared.Add((cardKey, slot));

        public void Notice(string text)
        {
        }
    }
}
