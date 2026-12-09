using System.Windows;
using System.Windows.Controls;
using Theseus.App.Features.Events;
using Theseus.App.Features.Review;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Events;
using Theseus.Core.Features;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Core.Review;
using Theseus.Core.Transcripts;
using Theseus.Tests.Events;
using Theseus.Tests.Features;
using Theseus.Tests.Pack;
using Theseus.Tests.Views;

namespace Theseus.Tests.Review;

/// <summary>
/// The feature's templates, loaded on the shared STA host and laid out without being shown, and
/// what the module and its refresh participant put on the board.
/// </summary>
[TestFixture]
[NonParallelizable]
public class ReviewViewTests
{
    private const string Ask = "Please rename this method so that it says what it returns.";

    [Test]
    public void ReviewResources_HasATemplateForEveryViewModelTheFeatureShows()
    {
        WpfHost.Run(() =>
        {
            ReviewResources dictionary = new();

            foreach (Type shown in new[]
                     {
                         typeof(ReviewBadge), typeof(ReviewPullRequestHeading), typeof(ReviewCommentItem),
                         typeof(ReviewThreadItem), typeof(ReviewSectionViewModel),
                     })
            {
                Assert.That(dictionary[new DataTemplateKey(shown)], Is.InstanceOf<DataTemplate>(), shown.Name);
            }
        });
    }

    [Test]
    public void Badge_DrawsTheCountAndDrawsAWaitingOwnersCommentUnlikeThePlainCount()
    {
        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();

            FrameworkElement plain = Draw(new ReviewBadge(3, false));
            FrameworkElement waiting = Draw(new ReviewBadge(1, true));
            TextBlock plainWords = WpfHost.Descendants<TextBlock>(plain).Single();
            TextBlock waitingWords = WpfHost.Descendants<TextBlock>(waiting).Single();

            Assert.Multiple(() =>
            {
                Assert.That(WpfHost.VisibleText(plain), Is.EqualTo(new[] { "3 open threads" }));
                Assert.That(WpfHost.VisibleText(waiting), Is.EqualTo(new[] { "1 open thread, your comment waiting" }));
                Assert.That(waitingWords.FontWeight, Is.Not.EqualTo(plainWords.FontWeight));
                Assert.That(WpfHost.Descendants<Border>(waiting).First().BorderThickness,
                    Is.Not.EqualTo(WpfHost.Descendants<Border>(plain).First().BorderThickness));
                Assert.That(errors, Is.Empty);
            });
        });
    }

    [Test]
    public async Task DrawerSection_ShowsTheThreadsOfTheCardOnShowWithEachCommentsDeliveryAndSendsAThreadOnDemand()
    {
        using ReviewRig rig = new();
        await rig.WatchAsync();
        rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        await rig.SendAsync(ReviewRig.Thread(threadId: 7, status: PullRequestThreadStatus.Resolved, comments: ReviewRig.Owner(1, "An old point.", -600)));
        await rig.SendAsync(ReviewRig.Thread(threadId: 8, comments: [ReviewRig.Owner(2, "Old.", -600), ReviewRig.Owner(3, Ask, 5)]));
        await rig.DeliverAsync();
        IReadOnlyList<object> items = ReviewThreadItem.From((await rig.ViewAsync()).PullRequests, TimeZoneInfo.Utc);

        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard(ReviewRig.Card, "Card one").WithCard(ReviewRig.OtherCard, "Card two"));
        ReviewSectionViewModel section = WpfHost.Run(() => new ReviewSectionViewModel(fixture.Shell.Drawer, async (card, url, thread, token) =>
            (await rig.Service.SendThreadAsync(card, url, thread, token))!.Id));

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();
            fixture.Shell.Refresh();
            section.Show(new Dictionary<string, IReadOnlyList<object>> { [ReviewRig.Card] = items });

            fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card(ReviewRig.OtherCard));
            List<string> other = [.. WpfHost.VisibleText(Draw(section, 480, 600))];
            fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card(ReviewRig.Card));
            FrameworkElement drawn = Draw(section, 480, 600);
            List<string> shown = [.. WpfHost.VisibleText(drawn)];
            Button send = WpfHost.Descendants<Button>(drawn).First();

            Assert.Multiple(() =>
            {
                Assert.That(other, Is.EqualTo(new[] { "No review threads on the pull requests this card watches." }));
                Assert.That(shown, Is.EqualTo(new[]
                {
                    "Pull request 123: Add the thing",
                    "Send to session", $"Thread 8, open: {ReviewRig.File} line 42 at 2222222",
                    $"{ReviewRig.OwnerName} (owner), 1 Jan 23:00", "Old.", "not delivered: before watching began",
                    $"{ReviewRig.OwnerName} (owner), 2 Jan 09:05", Ask, "waiting",
                    "Send to session", $"Thread 7, resolved: {ReviewRig.File} line 42 at 2222222",
                    $"{ReviewRig.OwnerName} (owner), 1 Jan 23:00", "An old point.", "not delivered: before watching began",
                }));
                Assert.That(send.Command.CanExecute(send.CommandParameter), Is.True);
                Assert.That(errors, Is.Empty);
            });

            send.Command.Execute(send.CommandParameter);
        });

        await ScriptedSource.UntilAsync("the thread to be sent", () => rig.Pending().Any(message => message.Kind == ReviewService.ThreadKind));
        await ScriptedSource.UntilAsync("the section to say so", () => WpfHost.Run(() => section.HasStatus));

        Assert.That(rig.Pending().Single(message => message.Kind == ReviewService.ThreadKind).Text, Does.StartWith("Review thread 8 on pull request 123"));
    }

    [Test]
    public async Task Register_WithNoPackRegistersNothing()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());

        WpfHost.Run(() => fixture.Registry.Run([new EventsModule(), new ReviewModule()]));

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Registry.Contributions<IMcpTool>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<IRefreshParticipant>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<MessageKindInfo>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<DrawerSectionRegistration>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<ResourceDictionary>(), Is.Empty);
            Assert.That(Directory.Exists(Path.Combine(fixture.Paths.DataDirectory, "review")), Is.False);
        });
    }

    [Test]
    public async Task Register_WithAnEventSourceRegistersTheToolKindsSectionAndParticipant()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture(PackLoader.Load(TestPacks.Folder("events"))));

        WpfHost.Run(() => fixture.Registry.Run([new EventsModule(), new ReviewModule()]));

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Registry.Contributions<IMcpTool>().Select(tool => tool.Name), Does.Contain(ReviewThreadsTool.ToolName));
            Assert.That(fixture.Registry.Contributions<MessageKindInfo>(), Is.SupersetOf(ReviewService.Kinds));
            Assert.That(fixture.Registry.Contributions<DrawerSectionRegistration>().Select(section => section.Title), Does.Contain("Review"));
            Assert.That(fixture.Registry.Contributions<IRefreshParticipant>().Select(participant => (participant.Name, participant.MinimumInterval)),
                Does.Contain(("review threads", TimeSpan.FromSeconds(2))));
            Assert.That(fixture.Registry.Contributions<ResourceDictionary>().OfType<ReviewResources>(), Has.Exactly(1).Items);
        });
    }

    [Test]
    public async Task Register_RefusesAnUnknownDeliverFromSetting()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture(PackLoader.Load(TestPacks.Folder("events"))));
        Directory.CreateDirectory(fixture.Paths.FeaturesDirectory);
        await File.WriteAllTextAsync(Path.Combine(fixture.Paths.FeaturesDirectory, "review.json"), """{ "deliverFrom": "colleagues" }""");

        InvalidOperationException? refused = Assert.Throws<InvalidOperationException>(() =>
            WpfHost.Run(() => fixture.Registry.Run([new EventsModule(), new ReviewModule()])));

        Assert.That(refused!.Message, Does.Contain("deliverFrom is 'colleagues'"));
    }

    [Test]
    public async Task GatherAsync_PutsTheBadgeOnAWatchingCardAndSetsEqualFacetsWhenNothingChanged()
    {
        using ReviewRig rig = new();
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        using PullRequestFeed feed = new(new PullRequestLedgerFile(Path.Combine(rig.Folder, "ledger.json")), rig.Clock);
        TranscriptFollower transcripts = new(Path.Combine(rig.Folder, "projects"), Path.Combine(rig.Folder, "offsets.json"),
            path => File.OpenRead(path));
        ReviewSectionViewModel section = WpfHost.Run(() => new ReviewSectionViewModel(fixture.Shell.Drawer, (_, _, _, _) => Task.FromResult(string.Empty)));
        CardWatchStore watchStore = new(rig.Data);
        using CardWatchList watches = new(watchStore, new WatchBook(watchStore), new WatchListBuilder(
            card => [.. PullRequestExtractor.Extract(card.Prompt).Select(number => new PullRequestLink(number, Pr.Url))], rig.Data, watchStore));
        ReviewParticipant participant = new(
            watches,
            feed, rig.Service, transcripts, rig.Ledger, rig.Mailbox, section, TimeZoneInfo.Utc);
        BoardSnapshot snapshot = new([Card(ReviewRig.Card, "Address the review of PR 123."), Card(ReviewRig.OtherCard, "Nothing to watch.")], [], Pr.T0);
        RecordingSurface empty = new();
        RecordingSurface first = new();
        RecordingSurface second = new();

        (await participant.GatherAsync(snapshot, CancellationToken.None))(empty);
        rig.Clock.UtcNow = Pr.T0.AddMinutes(5);
        await rig.SendAsync(ReviewRig.Thread(comments: ReviewRig.Owner(1, Ask, 5)));
        (await participant.GatherAsync(snapshot, CancellationToken.None))(first);
        (await participant.GatherAsync(snapshot, CancellationToken.None))(second);

        Assert.Multiple(() =>
        {
            Assert.That(empty.Cleared, Does.Contain((ReviewRig.Card, ReviewParticipant.BadgeSlot)));
            Assert.That(first.Facets[(ReviewRig.Card, ReviewParticipant.BadgeSlot)].ViewModel, Is.EqualTo(new ReviewBadge(1, true)));
            Assert.That(first.Cleared, Does.Contain((ReviewRig.OtherCard, ReviewParticipant.BadgeSlot)));
            Assert.That(second.Facets, Is.EqualTo(first.Facets), "an unchanged board sets equal facets, which the board does not redraw");
            Assert.That(rig.Pending().Single().Text, Does.EndWith(Ask), "delivered once over two gathers");
            Assert.That(first.Notices, Is.Empty);
        });
    }

    private static Workstream Card(string key, string prompt) =>
        new(key, key, "#208DD7", false, @"<root>\sample-repo", [], prompt, 0, "Doing", false, false, false, null, [], null, Pr.T0);

    private static IDisposable Templates()
    {
        ReviewResources dictionary = new();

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

        public void SetFacet(string cardKey, CardFacet facet) => Facets[(cardKey, facet.Slot)] = facet;

        public void ClearFacet(string cardKey, string slot) => Cleared.Add((cardKey, slot));

        public void Notice(string text) => Notices.Add(text);
    }
}
