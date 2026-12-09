using System.Text.Json.Nodes;
using System.Windows;
using Theseus.App;
using Theseus.App.Features;
using Theseus.App.Features.Locks;
using Theseus.App.Features.Pack;
using Theseus.App.Features.Walk;
using Theseus.App.Views;
using Theseus.Core.Features;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Core.Settings;
using Theseus.Core.Walk;
using Theseus.Tests.Features;
using Theseus.Tests.Pack;
using Theseus.Tests.Views;

namespace Theseus.Tests.Walk;

/// <summary>The module over the whole shell, and its templates loaded on the shared STA host over the real window, laid out unshown.</summary>
[TestFixture]
[NonParallelizable]
public class WalkModuleTests
{
    private const string Hook = @"C:\kit\Theseus.Hook.exe";

    [Test]
    public async Task Register_WithNoPackAddsNothing()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        WpfHost.Run(() => fixture.Run(new PackModule(), new LocksModule(), new WalkModule()));

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Registry.Contributions<IMcpTool>().Select(tool => tool.Name), Has.None.Contain("case"));
            Assert.That(fixture.Registry.Contributions<IRefreshParticipant>().OfType<WalkParticipant>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<DrawerSectionRegistration>().Select(section => section.Title), Has.No.Member(WalkModule.DrawerTitle));
        });
    }

    [Test]
    public async Task Register_WithPackStagesAddsToolsKindParticipantAndDrawerSection()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture(WalkPack()));
        WpfHost.Run(() => fixture.Run(new PackModule(), new LocksModule(WalkPack()), new WalkModule()));

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Registry.Contributions<IMcpTool>().Select(tool => tool.Name), Is.SupersetOf(new[] { WalkTools.Record, WalkTools.List }));
            Assert.That(fixture.Registry.Contributions<MessageKindInfo>(), Does.Contain(WalkService.Kind));
            Assert.That(fixture.Registry.Contributions<IRefreshParticipant>().OfType<WalkParticipant>().Single().MinimumInterval,
                Is.EqualTo(TimeSpan.FromSeconds(2)));
            Assert.That(fixture.Registry.Contributions<DrawerSectionRegistration>().Select(section => section.Title), Does.Contain(WalkModule.DrawerTitle));
        });
    }

    [Test]
    public void WalkResources_LoadsATemplateForEveryTypeItDraws()
    {
        WpfHost.Run(() =>
        {
            WalkResources dictionary = new();

            foreach (Type type in new[]
                     {
                         typeof(StageLocksBadge), typeof(CaseCountsBadge), typeof(WalkLockRow), typeof(WalkCaseRow), typeof(WalkPastPassRow),
                         typeof(WalkDrawerSectionViewModel),
                     })
            {
                Assert.That(dictionary[new DataTemplateKey(type)], Is.InstanceOf<DataTemplate>(), type.Name);
            }
        });
    }

    [Test]
    public void CaseCountsBadge_IsEqualForTheSameCountsSoAnUnchangedBadgeIsNotRedrawn()
    {
        WalkPass pass = new("Walk", DateTimeOffset.UnixEpoch, null,
        [
            new WalkCase("one", new CaseRecord(CaseResult.Passed, null, null, DateTimeOffset.UnixEpoch), []),
            new WalkCase("two", new CaseRecord(CaseResult.Failed, null, null, DateTimeOffset.UnixEpoch), []),
        ]);

        Assert.That(CaseCountsBadge.For(pass), Is.EqualTo(CaseCountsBadge.For(pass with { Cases = [.. pass.Cases] }))
            .And.EqualTo(new CaseCountsBadge("cases 1 passed, 1 failed", true)));
    }

    [Test]
    public async Task MainWindow_DrawsTheBadgesAndTheDrawerSectionOfACardInAStage()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture(WalkPack()).WithCard("card-one", "Card one"));
        ISettingsStore settings = fixture.Registry.Service<ISettingsStore>();
        settings.Write(settings.Read() with { Lanes = ["New", "Doing", "Walk"] });
        (FrameworkElement root, IReadOnlyList<ResourceDictionary> resources) = WpfHost.Run(() => Open(fixture));

        try
        {
            WalkParticipant participant = fixture.Registry.Contributions<IRefreshParticipant>().OfType<WalkParticipant>().Single();
            IMcpTool record = fixture.Registry.Contributions<IMcpTool>().Single(tool => tool.Name == WalkTools.Record);
            McpSession session = new("session-1", "card-one", "Card one");

            await GatherAsync(fixture, participant);
            await record.CallAsync(session, new JsonObject { ["name"] = "sign in", ["result"] = "passed" }, CancellationToken.None);
            await record.CallAsync(session, new JsonObject { ["name"] = "search", ["result"] = "failed", ["note"] = "no results" }, CancellationToken.None);

            WpfHost.Run(() => fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("card-one")));
            Action<IBoardSurface> apply = await GatherAsync(fixture, participant);

            WpfHost.Run(() =>
            {
                IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
                apply(new BoardSurface(fixture.Facets, fixture.Presenter, _ => { }));
                WpfHost.Layout(root);

                DetailDrawer drawer = WpfHost.Descendants<DetailDrawer>(root).Single();
                IReadOnlyList<string> drawerText = WpfHost.VisibleText(drawer);

                Assert.Multiple(() =>
                {
                    Assert.That(WpfHost.VisibleText(root), Does.Contain(StageLocksBadge.NotHeld));
                    Assert.That(WpfHost.VisibleText(root), Does.Contain("cases 1 passed, 1 failed"));
                    Assert.That(drawerText, Does.Contain("Stage: Walk"), "the section is titled with the stage the card is in");
                    Assert.That(drawerText, Does.Contain("Walk"));
                    Assert.That(drawerText, Does.Contain("sample-stack: not held by this card; free"));
                    Assert.That(drawerText, Does.Contain("sign in: passed"));
                    Assert.That(drawerText, Does.Contain("search: failed"));
                    Assert.That(drawerText, Does.Contain("no results"));
                    Assert.That(drawerText, Does.Contain("Claim stage locks"));
                    Assert.That(errors, Is.Empty);
                });
            });
        }
        finally
        {
            WpfHost.Run(() =>
            {
                foreach (ResourceDictionary dictionary in resources)
                {
                    Application.Current.Resources.MergedDictionaries.Remove(dictionary);
                }
            });
        }
    }

    private static PackBinding WalkPack() => PackLoader.Load(TestPacks.Folder("walk")) is PackBinding.Loaded loaded
        ? loaded
        : throw new InvalidOperationException("The walk test pack did not load.");

    private static Task<Action<IBoardSurface>> GatherAsync(ShellFixture fixture, WalkParticipant participant)
    {
        BoardSnapshot snapshot = WpfHost.Run(() => new BoardSnapshot(
            [.. fixture.Board.Cards.Select(card => card.Workstream with { Column = "Walk" })], [], DateTimeOffset.UtcNow));

        return participant.GatherAsync(snapshot, CancellationToken.None);
    }

    private static (FrameworkElement Root, IReadOnlyList<ResourceDictionary> Resources) Open(ShellFixture fixture)
    {
        fixture.Run(new PackModule(), new LocksModule(WalkPack()), new WalkModule());
        IReadOnlyList<ResourceDictionary> resources = fixture.Registry.Contributions<ResourceDictionary>();

        foreach (ResourceDictionary dictionary in resources)
        {
            Application.Current.Resources.MergedDictionaries.Add(dictionary);
        }

        fixture.Shell.Refresh();

        MainWindow window = new() { DataContext = fixture.Shell };
        FrameworkElement root = (FrameworkElement)window.Content;
        WpfHost.Layout(root);

        return (root, resources);
    }
}
