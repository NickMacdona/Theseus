using System.Windows;
using System.Windows.Controls;
using Theseus.App.Features.Events;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Events;
using Theseus.Core.Features;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Tests.Features;
using Theseus.Tests.Pack;
using Theseus.Tests.Views;

namespace Theseus.Tests.Events;

/// <summary>
/// The feature's templates, loaded on the shared STA host and laid out without being shown, and
/// what the module and its refresh participant put on the board.
/// </summary>
[TestFixture]
[NonParallelizable]
public class EventsViewTests
{
    [Test]
    public void EventsResources_HasATemplateForEveryViewModelTheFeatureShows()
    {
        WpfHost.Run(() =>
        {
            EventsResources dictionary = new();

            foreach (Type shown in new[]
                     {
                         typeof(PullRequestBadge), typeof(PullRequestOverflowBadge), typeof(PullRequestDetail),
                         typeof(PullRequestsSectionViewModel), typeof(EventSourceRow), typeof(EventSourcesPanelViewModel),
                     })
            {
                Assert.That(dictionary[new DataTemplateKey(shown)], Is.InstanceOf<DataTemplate>(), shown.Name);
            }
        });
    }

    [Test]
    public void Badge_DrawsTheIdStatusChecksAndTargetMarkWithStaleUnlikePassedAndLeavesThreadsToTheReviewBadge()
    {
        PullRequestLedger ledger = new();
        ledger.Apply(Pr.State(open: 2, checks: Pr.Build("b1", PullRequestCheckState.Passed)));
        PullRequestRecord moved = ledger.Apply(Pr.State(open: 2, target: Pr.MovedTarget, minute: 1, checks: Pr.Build("b1", PullRequestCheckState.Passed))).Record;
        PullRequestRecord stale = ledger.Apply(Pr.State(open: 2, target: Pr.MovedTarget, minute: 2, checks: Pr.Build("b1", PullRequestCheckState.Expired))).Record;

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();

            FrameworkElement passedChip = Draw(PullRequestView.Badge(moved));
            FrameworkElement staleChip = Draw(PullRequestView.Badge(stale));
            TextBlock passedWord = WpfHost.Descendants<TextBlock>(passedChip).Single(text => text.Text == "passed");
            TextBlock staleWord = WpfHost.Descendants<TextBlock>(staleChip).Single(text => text.Text == "STALE");

            Assert.Multiple(() =>
            {
                Assert.That(WpfHost.VisibleText(passedChip), Is.EqualTo(new[] { "PR 123", "active", "passed", "target moved" }));
                Assert.That(WpfHost.VisibleText(staleChip), Is.EqualTo(new[] { "PR 123", "active", "STALE" }));
                Assert.That(staleWord.FontWeight, Is.Not.EqualTo(passedWord.FontWeight));
                Assert.That(staleWord.Foreground.ToString(), Is.Not.EqualTo(passedWord.Foreground.ToString()));
                Assert.That(WpfHost.Descendants<Border>(staleChip).First().BorderThickness,
                    Is.Not.EqualTo(WpfHost.Descendants<Border>(passedChip).First().BorderThickness));
                Assert.That(errors, Is.Empty);
            });
        });
    }

    [Test]
    public void Badge_CountsTheMovesOfTheTargetSinceTheLastValidationThoughOnlyTheFirstWasSaid()
    {
        PullRequestCheck passed = Pr.Build("b1", PullRequestCheckState.Passed);
        PullRequestLedger ledger = new();
        ledger.Apply(Pr.State(checks: passed));
        ledger.Apply(Pr.State(target: Pr.MovedTarget, minute: 1, checks: passed));
        ledger.Apply(Pr.State(target: Pr.Merge, minute: 2, checks: passed));
        PullRequestRecord record = ledger.Apply(Pr.State(target: Pr.OldHead, minute: 3, checks: passed)).Record;

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();

            Assert.Multiple(() =>
            {
                Assert.That(WpfHost.VisibleText(Draw(PullRequestView.Badge(record))), Is.EqualTo(new[] { "PR 123", "active", "passed", "target moved 3 times" }));
                Assert.That(PullRequestView.Detail(record, TimeZoneInfo.Utc).Summary, Does.Contain("The target branch has moved 3 times since the build checks ran."));
                Assert.That((int?)PullRequestView.Facts(record)["targetMovesSinceBuildChecks"], Is.EqualTo(3));
                Assert.That(errors, Is.Empty);
            });
        });
    }

    [Test]
    public void Badge_ShowsConflictsWhileTheyLast()
    {
        PullRequestLedger ledger = new();
        PullRequestRecord conflicted = ledger.Apply(Pr.State(mergeStatus: PullRequestMergeStatus.Conflicts, checks: Pr.Build("b1", PullRequestCheckState.Passed))).Record;
        PullRequestRecord recomputing = ledger.Apply(Pr.State(minute: 1, mergeStatus: PullRequestMergeStatus.Unknown, checks: Pr.Build("b1", PullRequestCheckState.Passed))).Record;
        PullRequestRecord cleared = ledger.Apply(Pr.State(minute: 2, mergeStatus: PullRequestMergeStatus.Clean, checks: Pr.Build("b1", PullRequestCheckState.Passed))).Record;

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();

            Assert.Multiple(() =>
            {
                Assert.That(WpfHost.VisibleText(Draw(PullRequestView.Badge(conflicted))), Is.EqualTo(new[] { "PR 123", "active", "passed", "conflicts" }));
                Assert.That(WpfHost.VisibleText(Draw(PullRequestView.Badge(recomputing))), Is.EqualTo(new[] { "PR 123", "active", "passed", "conflicts" }),
                    "a host recomputing says nothing new");
                Assert.That(WpfHost.VisibleText(Draw(PullRequestView.Badge(cleared))), Is.EqualTo(new[] { "PR 123", "active", "passed" }));
                Assert.That(PullRequestView.Detail(conflicted, TimeZoneInfo.Utc).Summary, Does.Contain("Has conflicts with main."));
                Assert.That(PullRequestView.Detail(cleared, TimeZoneInfo.Utc).Summary, Does.Not.Contain("conflicts"));
                Assert.That(errors, Is.Empty);
            });
        });
    }

    [Test]
    public void Badge_OfAMergedPullRequestShowsOnlyThatItMerged()
    {
        PullRequestRecord merged = new PullRequestLedger()
            .Apply(Pr.State(PullRequestStatus.Merged, merge: Pr.Merge, open: 3, checks: Pr.Build("b1", PullRequestCheckState.Failed))).Record;

        WpfHost.Run(() =>
        {
            using IDisposable templates = Templates();

            Assert.That(WpfHost.VisibleText(Draw(PullRequestView.Badge(merged))), Is.EqualTo(new[] { "PR 123", "merged" }));
            Assert.That(WpfHost.VisibleText(Draw(new PullRequestOverflowBadge(3))), Is.EqualTo(new[] { "+3" }));
        });
    }

    [Test]
    public void Badge_IsEqualToAnotherMadeFromTheSameRecordSoAnUnchangedCardIsLeftAlone()
    {
        PullRequestRecord record = new PullRequestLedger().Apply(Pr.State(checks: Pr.Build("b1", PullRequestCheckState.Passed))).Record;

        PullRequestBadge badge = PullRequestView.Badge(record);
        PullRequestDetail detail = PullRequestView.Detail(record, TimeZoneInfo.Utc);

        Assert.That(PullRequestView.Badge(record), Is.EqualTo(badge).And.Not.SameAs(badge));
        Assert.That(PullRequestView.Detail(record, TimeZoneInfo.Utc), Is.EqualTo(detail).And.Not.SameAs(detail));
    }

    [Test]
    public async Task DrawerSection_ListsTheWatchedPullRequestsOfTheCardOnShowInWords()
    {
        PullRequestLedger ledger = new();
        ledger.Apply(Pr.State(checks: [Pr.Build("b1", PullRequestCheckState.Pending, name: "Validate"), Pr.Policy("p1", PullRequestCheckState.Failed)]));
        PullRequestRecord record = ledger.Apply(Pr.State(minute: 5, open: 1, checks:
            [Pr.Build("b1", PullRequestCheckState.Failed, name: "Validate"), Pr.Policy("p1", PullRequestCheckState.Failed)])).Record;

        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one").WithCard("card-two", "Card two"));

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();
            fixture.Shell.Refresh();
            PullRequestsSectionViewModel section = new(fixture.Shell.Drawer);
            section.Show(new Dictionary<string, IReadOnlyList<PullRequestDetail>>
            {
                ["card-one"] = [PullRequestView.Detail(record, TimeZoneInfo.Utc), PullRequestView.NotSeen("https://example.test/pr/9")],
            });

            fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("card-two"));
            List<string> other = [.. WpfHost.VisibleText(Draw(section, 420, 400))];
            fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("card-one"));
            List<string> shown = [.. WpfHost.VisibleText(Draw(section, 420, 400))];

            Assert.Multiple(() =>
            {
                Assert.That(other, Is.EqualTo(new[] { "This card watches no pull requests." }));
                Assert.That(shown, Is.EqualTo(new[]
                {
                    "Pull request 123 in sample-repo: Add the thing",
                    "Active since 2 Jan 09:00, feature/sample into main.\nHead 2222222; target 4c4c4c4.\nBuild checks failed since 2 Jan 09:05.\nThreads: 1 open, 0 resolved.",
                    "Validate (build): failed on 2222222, since 2 Jan 09:05\npolicy p1 (policy): failed, since 2 Jan 09:00",
                    "https://example.test/pr/9",
                    "Not seen yet: no event source has reported this pull request.",
                }));
                Assert.That(errors, Is.Empty);
            });
        });
    }

    [Test]
    public void SourcesPanel_ShowsEachSourceWithItsStateMessageAndCounts()
    {
        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();
            EventSourcesPanelViewModel panel = new();
            panel.Show(
            [
                new EventSourceStatus("pull-requests", EventSourceState.Running, "Polling 3 pull requests.", 0, 0),
                new EventSourceStatus("second", EventSourceState.Failed, "It exited with code 3.", 2, 4),
            ]);

            Assert.That(WpfHost.VisibleText(Draw(panel, 300, 400)), Is.EqualTo(new[]
            {
                "Event sources",
                "running", "pull-requests", "Polling 3 pull requests.",
                "FAILED", "second", "It exited with code 3.", "restarted 4 times, 2 lines skipped; the log has each one",
            }));
            Assert.That(errors, Is.Empty);
        });
    }

    [Test]
    public async Task Register_WithNoPackOffersTheFeedAndNothingElse()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());

        WpfHost.Run(() => fixture.Registry.Run([new EventsModule()]));

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Registry.Service<IPullRequestFeed>(), Is.Not.Null);
            Assert.That(fixture.Registry.Contributions<IMcpTool>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<IRefreshParticipant>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<MessageKindInfo>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<PanelRegistration>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<DrawerSectionRegistration>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<ResourceDictionary>(), Is.Empty);
            Assert.That(Directory.Exists(Path.Combine(fixture.Paths.DataDirectory, "events")), Is.False);
        });
    }

    [TestCase("invalid-bad-json")]
    [TestCase("synthetic-without-sources")]
    public async Task Register_WithAnInvalidPackOrOneWithoutEventSourcesStartsNothing(string pack)
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        PackBinding binding = pack == "synthetic-without-sources"
            ? new PackBinding.Loaded(((PackBinding.Loaded)PackLoader.Load(TestPacks.Folder("synthetic"))).Manifest with { EventSources = [] })
            : PackLoader.Load(TestPacks.Folder(pack));
        FeatureRegistry registry = Registry(fixture, binding);

        WpfHost.Run(() => registry.Run([new EventsModule()]));

        Assert.That(registry.Contributions<IRefreshParticipant>(), Is.Empty);
        Assert.That(registry.Contributions<IMcpTool>(), Is.Empty);
    }

    [Test]
    public async Task Register_WithAPackThatHasEventSourcesRegistersTheFeatureAndStartsNoProcessYet()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        FeatureRegistry registry = Registry(fixture, PackLoader.Load(TestPacks.Folder("events")));

        WpfHost.Run(() => registry.Run([new EventsModule()]));

        Assert.Multiple(() =>
        {
            Assert.That(registry.Contributions<IMcpTool>().Select(tool => tool.Name),
                Is.EqualTo(new[] { "watch_pull_request", "unwatch_pull_request" }));
            Assert.That(registry.Contributions<IRefreshParticipant>().Select(participant => (participant.Name, participant.MinimumInterval)),
                Is.EqualTo(new[] { ("pull request events", TimeSpan.FromSeconds(5)) }));
            Assert.That(registry.Contributions<MessageKindInfo>(), Is.EqualTo(PullRequestFactRouter.Kinds));
            Assert.That(registry.Contributions<PanelRegistration>().Single().Title, Is.EqualTo("Events"));
            Assert.That(registry.Contributions<DrawerSectionRegistration>().Single().Title, Is.EqualTo("Pull requests"));
            Assert.That(registry.Contributions<ResourceDictionary>().Single(), Is.InstanceOf<EventsResources>());
            Assert.That(((EventSourcesPanelViewModel)registry.Contributions<PanelRegistration>().Single().ViewModel).Sources, Is.Empty,
                "sources start with the first refresh, once the board's watch list is known");
        });
    }

    [Test]
    public async Task GatherAsync_PutsABadgePerWatchedPullRequestOnItsCardUpToTheCapAndCountsTheRest()
    {
        string folder = Pr.TempFolder("participant");

        try
        {
            await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
            CardDataStore data = new(Path.Combine(folder, "cards"));
            CardWatchStore store = new(data);
            WatchBook book = new(store);
            using PullRequestFeed feed = new(new PullRequestLedgerFile(Path.Combine(folder, "ledger.json")), new Pr.Clock());
            await using EventSourceHost host = new([], new PackProcessRunner(), EventSourceOptions.Default, () => book.WatchLine, feed.AcceptAsync, new Pr.Clock());
            PullRequestsSectionViewModel section = WpfHost.Run(() => new PullRequestsSectionViewModel(fixture.Shell.Drawer));
            using CardWatchList watches = new(store, book,
                new WatchListBuilder(card => [.. PullRequestExtractor.Extract(card.Prompt).Select(number =>
                    new PullRequestLink(number, $"https://example.test/pr/{number}"))], data, store));
            PullRequestEventsParticipant participant = new(
                watches, feed, host, section, new EventSourcesPanelViewModel(), TimeZoneInfo.Utc);

            for (int id = 1; id <= 6; id++)
            {
                await feed.AcceptAsync(new EventLine.State(Pr.State(
                    id == 2 ? PullRequestStatus.Merged : PullRequestStatus.Active, id: id, url: $"https://example.test/pr/{id}")), CancellationToken.None);
            }

            BoardSnapshot snapshot = new(
            [
                Card("card-one", "PR 1, PR 2, PR 3, PR 4, PR 5, PR 6 and PR 77"),
                Card("card-two", "PR 3"),
                Card("card-three", "Nothing to watch."),
            ], [], Pr.T0);
            RecordingSurface first = new();
            RecordingSurface second = new();

            (await participant.GatherAsync(snapshot, CancellationToken.None))(first);
            (await participant.GatherAsync(snapshot, CancellationToken.None))(second);

            Assert.Multiple(() =>
            {
                Assert.That(first.Badges("card-one").OfType<PullRequestBadge>().Select(badge => (badge.Id, badge.Status)), Is.EqualTo(new[]
                {
                    (1, "active"), (3, "active"), (4, "active"), (5, "active"),
                }), "active pull requests come first, and four are shown");
                Assert.That(first.Badges("card-one").OfType<PullRequestOverflowBadge>().Single().Text, Is.EqualTo("+2"));
                Assert.That(first.Badges("card-two").OfType<PullRequestBadge>().Select(badge => badge.Id), Is.EqualTo(new[] { 3 }));
                Assert.That(first.Badges("card-three"), Is.Empty);
                Assert.That(second.Facets, Is.EqualTo(first.Facets), "an unchanged board sets equal facets, which the board does not redraw");
                Assert.That(first.Cleared, Does.Contain(("card-two", PullRequestEventsParticipant.Slot(1))).And.Contain(("card-two", PullRequestEventsParticipant.MoreSlot)));
                Assert.That(first.Notices, Is.Empty);
                Assert.That(book.Find("card-one")!.PullRequests, Has.Count.EqualTo(7));
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task GatherAsync_StartsTheSourcesAndNoticesOneThatStopsBeingWell()
    {
        string folder = Pr.TempFolder("participant");
        using ScriptedSource source = new();

        try
        {
            await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
            CardDataStore data = new(Path.Combine(folder, "cards"));
            CardWatchStore store = new(data);
            WatchBook book = new(store);
            using PullRequestFeed feed = new(new PullRequestLedgerFile(Path.Combine(folder, "ledger.json")), new Pr.Clock());
            await using EventSourceHost host = new([source.Source("quick-exit")], new PackProcessRunner(), source.Options,
                () => book.WatchLine, feed.AcceptAsync, new Pr.Clock());
            EventSourcesPanelViewModel panel = new();
            using CardWatchList watches = new(store, book, new WatchListBuilder(_ => [], data, store));
            PullRequestEventsParticipant participant = new(watches, feed, host,
                WpfHost.Run(() => new PullRequestsSectionViewModel(fixture.Shell.Drawer)), panel, TimeZoneInfo.Utc);
            BoardSnapshot snapshot = new([], [], Pr.T0);
            RecordingSurface surface = new();

            (await participant.GatherAsync(snapshot, CancellationToken.None))(surface);
            await ScriptedSource.UntilAsync("the source to be reported as failed", () => host.Statuses[0].State == EventSourceState.Failed);
            (await participant.GatherAsync(snapshot, CancellationToken.None))(surface);
            (await participant.GatherAsync(snapshot, CancellationToken.None))(surface);

            Assert.That(surface.Notices.Count(notice => notice.Contains("is failed")), Is.EqualTo(1), "a state is noticed when it changes, not on every refresh");
            Assert.That(surface.Notices[^1], Does.StartWith("Event source quick-exit is failed. It exited with code 3."));
            Assert.That(panel.Sources.Single().State, Is.EqualTo("FAILED"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static FeatureRegistry Registry(ShellFixture fixture, PackBinding pack)
    {
        FeatureRegistry registry = new();

        registry.AddService(pack);
        registry.AddService(fixture.Paths);
        registry.AddService<ISystemClock>(new Pr.Clock());
        registry.AddService(fixture.Registry.Service<IRefreshRequests>());
        registry.AddService(fixture.Registry.Service<ICardDataStore>());
        registry.AddService(fixture.Registry.Service<ICardLog>());
        registry.AddService(fixture.Registry.Service<ISessionMailbox>());
        registry.AddService(fixture.Registry.Service<MessageKinds>());
        registry.AddService(fixture.Registry.Service<DetailDrawerViewModel>());

        return registry;
    }

    private static Workstream Card(string key, string prompt) =>
        new(key, key, "#208DD7", false, @"<root>\sample-repo", [], prompt, 0, "Doing", false, false, false, null, [], null, Pr.T0);

    private static IDisposable Templates()
    {
        EventsResources dictionary = new();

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

        public List<string> Notices { get; } = [];

        public IReadOnlyList<object> Badges(string card) =>
            [.. Facets.Where(pair => pair.Key.Card == card).OrderBy(pair => pair.Value.Order).Select(pair => pair.Value.ViewModel)];

        public void SetFacet(string cardKey, CardFacet facet) => Facets[(cardKey, facet.Slot)] = facet;

        public void ClearFacet(string cardKey, string slot) => Cleared.Add((cardKey, slot));

        public void Notice(string text) => Notices.Add(text);
    }
}
