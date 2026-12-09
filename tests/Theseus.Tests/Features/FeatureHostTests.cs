using Theseus.App.Features;
using Theseus.App.Features.Board;
using Theseus.App.Features.Delivery;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Transcripts;
using Theseus.Tests.Views;
using Theseus.Core.Cards;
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
            "Board", "Delivery", "Stream", "Events", "Links", "Notes", "Inbox", "Lineage", "Review", "Locks", "Walk", "Time",
            "Liveness",
        }));
    }

    [Test]
    public void All_HasNoTwoModulesOfOneName()
    {
        Assert.That(FeatureModules.All.Select(module => module.Name), Is.Unique);
    }

    [Test]
    public void All_ModulesOtherThanTheBoardAndDeliveryRegisterNothingYet()
    {
        FeatureRegistry registry = new();

        registry.Run([.. FeatureModules.All.Where(module => module is not (BoardModule or DeliveryModule))]);

        Assert.That(registry.Contributions<IMcpTool>(), Is.Empty);
        Assert.That(registry.Contributions<IRefreshParticipant>(), Is.Empty);
        Assert.That(registry.Contributions<PanelRegistration>(), Is.Empty);
        Assert.That(registry.Contributions<DrawerSectionRegistration>(), Is.Empty);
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
