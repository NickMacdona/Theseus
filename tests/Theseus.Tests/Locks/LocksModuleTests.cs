using System.Windows;
using System.Windows.Controls;
using Theseus.App;
using Theseus.App.Features;
using Theseus.App.Features.Locks;
using Theseus.App.Views;
using Theseus.Core.Features;
using Theseus.Core.Launching;
using Theseus.Core.Locks;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Tests.Features;
using Theseus.Tests.Pack;
using Theseus.Tests.Views;

namespace Theseus.Tests.Locks;

/// <summary>The module over the whole shell, and its templates loaded on the shared STA host over the real window, laid out unshown.</summary>
[TestFixture]
[NonParallelizable]
public class LocksModuleTests
{
    private const string Hook = @"C:\kit\Theseus.Hook.exe";

    [Test]
    public async Task Register_WithNoPackIsInertButStillAnswersWhichLocksACardHolds()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        WpfHost.Run(() => fixture.Run(new LocksModule()));
        ILocks locks = fixture.Registry.Service<ILocks>();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(locks.Names, Is.Empty);
            Assert.That(await locks.HeldByAsync("card-one", CancellationToken.None), Is.Empty);
            Assert.That(fixture.Registry.Contributions<IMcpTool>().Select(tool => tool.Name), Has.None.Contain("lock"));
            Assert.That(fixture.Registry.Contributions<ILaunchContributor>().OfType<LockGuardContributor>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<IRefreshParticipant>().OfType<LocksParticipant>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<PanelRegistration>().Select(panel => panel.Title), Has.No.Member("Locks"));
            Assert.That(Directory.Exists(LockPaths.In(fixture.Paths.DataDirectory).Folder), Is.False, "nothing is written");
        });
    }

    [Test]
    public async Task Register_WithAPackWithLocksAddsToolsKindsGuardPanelAndWritesTheDefinitions()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        WpfHost.Run(() => fixture.Run(new LocksModule(LocksPack())));
        LockPaths paths = LockPaths.In(fixture.Paths.DataDirectory);

        LaunchDraft draft = Draft();
        fixture.Registry.Contributions<ILaunchContributor>().OfType<LockGuardContributor>().Single().Contribute(draft);

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Registry.Service<ILocks>().Names, Is.EqualTo(new[] { "sample-stack" }));
            Assert.That(fixture.Registry.Contributions<IMcpTool>().Select(tool => tool.Name),
                Is.SupersetOf(new[] { LockTools.Claim, LockTools.Release, LockTools.Status }));
            Assert.That(fixture.Registry.Contributions<MessageKindInfo>(), Is.SupersetOf(LockMessages.Kinds));
            Assert.That(draft.Hooks, Is.EqualTo(new[] { new LaunchHook("PreToolUse", "Bash|PowerShell", $"\"{Hook}\" guard") }));
            Assert.That(LockFiles.ReadDefinitions(paths.DefinitionsFile), Has.Count.EqualTo(1));
            Assert.That(LockFiles.ReadState(paths.StateFile).Single(), Is.EqualTo(LockState.Free("sample-stack")).Using<LockState>(SameState));
        });
    }

    [Test]
    public async Task Register_TakesTheShellToolMatcherFromTheFeatureSettings()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        await fixture.Registry.Service<IFeatureSettings>().WriteAsync(LocksSettings.FeatureName,
            new LocksSettings { ShellToolMatcher = "Bash" }, CancellationToken.None);
        WpfHost.Run(() => fixture.Run(new LocksModule(LocksPack())));

        LaunchDraft draft = Draft();
        fixture.Registry.Contributions<ILaunchContributor>().OfType<LockGuardContributor>().Single().Contribute(draft);

        Assert.That(draft.Hooks.Single().Matcher, Is.EqualTo("Bash"));
    }

    [Test]
    public async Task Register_RefusesABlankShellToolMatcher()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        await fixture.Registry.Service<IFeatureSettings>().WriteAsync(LocksSettings.FeatureName,
            new LocksSettings { ShellToolMatcher = " " }, CancellationToken.None);

        InvalidOperationException? thrown = WpfHost.Run(() =>
            Assert.Throws<InvalidOperationException>(() => fixture.Run(new LocksModule(LocksPack()))));

        Assert.That(thrown!.Message, Does.Contain("shellToolMatcher"));
    }

    [Test]
    public void LocksResources_LoadsATemplateForEveryTypeItDraws()
    {
        WpfHost.Run(() =>
        {
            LocksResources dictionary = new();

            foreach (Type type in new[] { typeof(LockBadge), typeof(LockRowViewModel), typeof(LocksPanelViewModel) })
            {
                Assert.That(dictionary[new DataTemplateKey(type)], Is.InstanceOf<DataTemplate>(), type.Name);
            }
        });
    }

    [Test]
    public async Task MainWindow_DrawsThePanelAndTheBadgesOfAHeldLock()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one").WithCard("card-two", "Card two"));
        (FrameworkElement root, IReadOnlyList<ResourceDictionary> resources) = WpfHost.Run(() => Open(fixture));

        try
        {
            ILocks locks = fixture.Registry.Service<ILocks>();
            await locks.ClaimAsync("sample-stack", new LockCard("card-one", "Card one"), null, CancellationToken.None);
            await locks.ClaimAsync("sample-stack", new LockCard("card-two", "Card two"), null, CancellationToken.None);

            IRefreshParticipant participant = fixture.Registry.Contributions<IRefreshParticipant>().OfType<LocksParticipant>().Single();
            BoardSnapshot snapshot = WpfHost.Run(() => new BoardSnapshot(
                [.. fixture.Board.Cards.Select(card => card.Workstream)], [], DateTimeOffset.UtcNow));
            Action<IBoardSurface> apply = await participant.GatherAsync(snapshot, CancellationToken.None);

            WpfHost.Run(() =>
            {
                IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
                apply(new BoardSurface(fixture.Facets, fixture.Presenter, _ => { }));
                PanelRegistration registration = fixture.Shell.Regions.SidePanels.Panels.Single(panel => panel.Title == "Locks");
                fixture.Shell.Regions.SidePanels.Selected = registration;
                LockRowViewModel row = ((LocksPanelViewModel)registration.ViewModel).Locks.Single();
                row.ReleaseCommand.Execute(null);
                WpfHost.Layout(root);

                SidePanel side = WpfHost.Descendants<SidePanel>(root).Single();
                IReadOnlyList<string> sideText = WpfHost.VisibleText(side);
                IReadOnlyList<string> buttons = [.. WpfHost.Descendants<Button>(side)
                    .Where(button => button.Content is string).Select(button => (string)button.Content)];

                Assert.Multiple(() =>
                {
                    Assert.That(WpfHost.VisibleText(root), Does.Contain("holds sample-stack"));
                    Assert.That(WpfHost.VisibleText(root), Does.Contain("waiting for sample-stack"));
                    Assert.That(sideText, Does.Contain("sample-stack"));
                    Assert.That(sideText, Has.Some.StartWith("Held by card \"Card one\" (card-one) since "));
                    Assert.That(sideText, Does.Contain("not running"));
                    Assert.That(sideText, Does.Contain("1. card \"Card two\" (card-two)"));
                    Assert.That(sideText, Does.Contain(row.ReleaseQuestion));
                    Assert.That(buttons, Is.SupersetOf(new[] { "Release", "Confirm release", "Cancel", "Hand over" }));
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

    private static PackBinding LocksPack() => PackLoader.Load(TestPacks.Folder("locks")) is PackBinding.Loaded loaded
        ? loaded
        : throw new InvalidOperationException("The locks test pack did not load.");

    private static LaunchDraft Draft() =>
        new(new LaunchSpec("session-1", LaunchMode.FirstRun, "claude.exe", @"C:\work", "card", "Begin.", []), "card-one", "launch1")
        {
            HookExecutablePath = Hook,
        };

    private static bool SameState(LockState left, LockState right) =>
        left.Name == right.Name && left.Holder == right.Holder && left.Waiting.SequenceEqual(right.Waiting);

    private static (FrameworkElement Root, IReadOnlyList<ResourceDictionary> Resources) Open(ShellFixture fixture)
    {
        fixture.Run(new LocksModule(LocksPack()));
        IReadOnlyList<ResourceDictionary> resources = fixture.Registry.Contributions<ResourceDictionary>();

        foreach (ResourceDictionary dictionary in resources)
        {
            Application.Current.Resources.MergedDictionaries.Add(dictionary);
        }

        fixture.Shell.IsSessionsPanelOpen = true;
        fixture.Shell.Refresh();

        MainWindow window = new() { DataContext = fixture.Shell };
        FrameworkElement root = (FrameworkElement)window.Content;
        WpfHost.Layout(root);

        return (root, resources);
    }
}
