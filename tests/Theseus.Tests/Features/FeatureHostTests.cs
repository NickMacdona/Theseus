using Theseus.App.Features;
using Theseus.App.Features.Board;
using Theseus.App.Features.Delivery;
using Theseus.App.Features.Notes;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Transcripts;
using Theseus.Tests.Views;
using Theseus.Core.Cards;
using Theseus.Core.Events;
using Theseus.Core.Features;
using Theseus.Core.Mcp;
using Theseus.Core.Refresh;
using Theseus.Tests.ViewModels;

namespace Theseus.Tests.Features;

[TestFixture]
public class FeatureHostTests
{
    [Test]
    public void All_ListsTheBoardModuleThenOneModulePerPlannedFeature()
    {
        Assert.That(FeatureModules.All.Select(module => module.Name), Is.EqualTo(new[]
        {
            "Board", "Delivery", "Pack", "Stream", "Events", "Links", "Notes", "Inbox", "Lineage", "Proposals", "Review", "Locks", "Walk", "Time",
            "Liveness",
        }));
    }

    [Test]
    public void All_HasNoTwoModulesOfOneName()
    {
        Assert.That(FeatureModules.All.Select(module => module.Name), Is.Unique);
    }

    [Test]
    public async Task All_EveryModuleFindsTheServicesItAsksForInWhatTheApplicationRegisters()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());

        Assert.That(() => WpfHost.Run(fixture.RunAll), Throws.Nothing,
            "a module asked for a service the composition root does not register");

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Registry.Contributions<IRefreshParticipant>().Select(participant => participant.Name),
                Is.SupersetOf(new[] { "session transcripts", "idle wake" }));
            Assert.That(fixture.Registry.Service<ISessionMailbox>(), Is.SameAs(fixture.Mailbox));
            Assert.That(fixture.Registry.Service<PackBinding>(), Is.SameAs(PackBinding.None.Instance));
            Assert.That(fixture.Registry.Service<ITranscriptFollower>(), Is.Not.Null);
            Assert.That(fixture.Registry.Service<MessageKinds>().Find(MessageKinds.Stop), Is.Not.Null);
            Assert.That(fixture.Registry.Service<SessionIndex>(), Is.Not.Null);
            Assert.That(fixture.Registry.Service<SessionsSeen>(), Is.Not.Null);
            Assert.That(fixture.Registry.Service<ICardWatchList>().Cards, Is.Empty, "the watch list is offered with no pack loaded");
            Assert.That(fixture.Registry.Service<CardWatchStore>(), Is.Not.Null);
            Assert.That(fixture.Registry.Service<IFeatureSettings>().PathFor("sample"),
                Is.EqualTo(Path.Combine(fixture.Paths.FeaturesDirectory, "sample.json")));
        });
    }

    [Test]
    public void BoardModule_FailsNamingTheServiceItCannotFind()
    {
        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => new FeatureRegistry().Run([new BoardModule()]))!;

        Assert.That(thrown.Message, Does.Contain("ISystemClock"));
    }

    [Test]
    public void SidePanels_OrdersByOrderAndShowsTheFirst()
    {
        PanelRegistration late = new("Late", 5, "late");
        PanelRegistration early = new("Early", 0, "early");
        PanelRegistration alsoEarly = new("Also early", 0, "also");

        SidePanelsViewModel panels = new([late, early, alsoEarly]);

        Assert.That(panels.Panels, Is.EqualTo(new[] { early, alsoEarly, late }));
        Assert.That(panels.Selected, Is.SameAs(early));
        Assert.That(panels.HasTabs, Is.True);
    }

    [Test]
    public void Registration_WithAChangingTitleSaysWhenItsTitleChangesAndOnlyThen()
    {
        ChangingTitle panelTitle = new("Inbox");
        ChangingTitle sectionTitle = new("Stage");
        PanelRegistration panel = new(panelTitle, 0, "panel");
        DrawerSectionRegistration section = new(sectionTitle, 0, "section");
        List<string?> changed = [];
        panel.PropertyChanged += (_, change) => changed.Add("panel." + change.PropertyName);
        section.PropertyChanged += (_, change) => changed.Add("section." + change.PropertyName);

        panelTitle.Text = "Inbox (2)";
        panelTitle.Text = "Inbox (2)";
        sectionTitle.Text = "Stage: Walk";

        Assert.Multiple(() =>
        {
            Assert.That((panel.Title, section.Title), Is.EqualTo(("Inbox (2)", "Stage: Walk")));
            Assert.That(changed, Is.EqualTo(new[] { "panel.Title", "section.Title" }));
            Assert.That(() => panelTitle.Text = " ", Throws.ArgumentException);
            Assert.That(new PanelRegistration("Fixed", 3, "vm").Title, Is.EqualTo("Fixed"));
        });
    }

    [Test]
    public async Task StopAllAsync_StopsLastRegisteredFirstAndNamesTheOneThatOverrunsOrFailsWithoutSkippingTheRest()
    {
        List<string> stopped = [];
        TaskCompletionSource never = new();
        ModuleStop[] stops =
        [
            new("first", () => { stopped.Add("first"); return ValueTask.CompletedTask; }),
            new("stuck", () => new ValueTask(never.Task)),
            new("broken", () => throw new InvalidOperationException("It would not stop.")),
            ModuleStop.Of("last", new Stoppable(() => stopped.Add("last"))),
        ];

        IReadOnlyList<string> notStopped = await ModuleStops.StopAllAsync(stops, TimeSpan.FromMilliseconds(200));

        Assert.Multiple(() =>
        {
            Assert.That(stopped, Is.EqualTo(new[] { "last", "first" }));
            Assert.That(notStopped, Is.EqualTo(new[] { "broken", "stuck" }));
        });
    }

    [Test]
    public async Task All_ModulesThatStartWorkersRegisterAStopAndNoneHooksTheApplicationsExit()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        WpfHost.Run(fixture.RunAll);

        Assert.That(fixture.Registry.Contributions<ModuleStop>().Select(stop => stop.Name),
            Is.EqualTo(new[] { "The Inbox notification icon", "The agent time tracker", "The sleep watch" }), "in registration order; stopped in reverse");
    }

    private sealed class Stoppable(Action onDispose) : IDisposable
    {
        public void Dispose() => onDispose();
    }

    [Test]
    public void SidePanels_HasNoTabsForOnePanel()
    {
        Assert.That(new SidePanelsViewModel([new PanelRegistration("Only", 0, "only")]).HasTabs, Is.False);
    }

    [Test]
    public void SidePanels_KeepsThePanelShowingWhenTheSelectionIsCleared()
    {
        PanelRegistration only = new("Only", 0, "only");
        SidePanelsViewModel panels = new([only]);

        panels.Selected = null;

        Assert.That(panels.Selected, Is.SameAs(only));
    }

    [Test]
    public void ShellRegions_OrdersDrawerSectionsByOrder()
    {
        FeatureRegistry registry = new();
        registry.Add(new DrawerSectionRegistration("Second", 2, "second"));
        registry.Add(new DrawerSectionRegistration("First", 1, "first"));

        ShellRegions regions = ShellRegions.From(registry);

        Assert.That(regions.DrawerSections.Select(section => section.Title), Is.EqualTo(new[] { "First", "Second" }));
    }

    [Test]
    public void Remove_RaisesCardRemovedWithTheKey()
    {
        BoardFixture fixture = new BoardFixture().With("card-one");
        fixture.Board.Refresh();
        List<string> removed = [];
        fixture.Board.CardRemoved += (_, key) => removed.Add(key);

        fixture.Board.Remove(fixture.Card("card-one")!);

        Assert.That(removed, Is.EqualTo(new[] { "card-one" }));
    }

    [Test]
    public void SetArchived_DoesNotRaiseCardRemoved()
    {
        BoardFixture fixture = new BoardFixture().With("card-one");
        fixture.Board.Refresh();
        List<string> removed = [];
        fixture.Board.CardRemoved += (_, key) => removed.Add(key);

        fixture.Board.SetArchived(fixture.Card("card-one")!, archived: true);

        Assert.That(removed, Is.Empty);
    }

    [Test]
    public void Refresh_RaisesRefreshedOnceWhenItHasFinished()
    {
        BoardFixture fixture = new BoardFixture().With("card-one");
        int cardsSeen = -1;
        int raised = 0;
        fixture.Board.Refreshed += (_, _) =>
        {
            raised++;
            cardsSeen = fixture.Board.Cards.Count();
        };

        fixture.Board.Refresh();

        Assert.That(raised, Is.EqualTo(1));
        Assert.That(cardsSeen, Is.EqualTo(1));
    }

    [Test]
    public async Task RemovedAsync_DeletesTheCardsFolder()
    {
        string root = Path.Combine(Path.GetTempPath(), $"theseus-cleanup-{Guid.NewGuid():N}");

        try
        {
            await new CardDataStore(root).WriteAsync("card-one", "sample", "x", CancellationToken.None);
            List<string> notices = [];

            await new CardCleanup(new CardFolders(root), notices.Add).RemovedAsync("card-one", CancellationToken.None);

            Assert.That(Directory.Exists(Path.Combine(root, "card-one")), Is.False);
            Assert.That(notices, Is.Empty);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task RemovedAsync_NoticesAFolderThatCouldNotBeRemoved()
    {
        List<string> notices = [];

        await new CardCleanup(new Refusing(), notices.Add).RemovedAsync("card-one", CancellationToken.None);

        Assert.That(notices, Has.Count.EqualTo(1));
        Assert.That(notices[0], Does.Contain("card-one").And.Contain("in use"));
    }

    private sealed class Refusing : ICardFolders
    {
        public Task RemoveAsync(string cardKey, CancellationToken cancellationToken) =>
            Task.FromException(new IOException("the folder is in use"));
    }
}
