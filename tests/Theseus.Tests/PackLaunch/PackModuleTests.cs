using Theseus.App.Features.Pack;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Tests.Features;
using Theseus.Tests.Pack;
using Theseus.Tests.Views;

namespace Theseus.Tests.PackLaunch;

[TestFixture]
public class PackModuleTests
{
    [Test]
    public async Task Register_WithNoPackOffersNoStagesAndAddsNothingToALaunch()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());

        WpfHost.Run(() => fixture.Run(new PackModule()));

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Registry.Service<IPackStages>().All, Is.Empty);
            Assert.That(fixture.Registry.Contributions<ILaunchContributor>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<MessageKindInfo>(), Is.Empty);
            Assert.That(fixture.Registry.Contributions<IRefreshParticipant>().Select(participant => participant.Name), Does.Not.Contain("pack stages"));
        });
    }

    [Test]
    public async Task Register_WithALoadedPackWrapsGuardsAndAnnouncesEveryLaunch()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture(PackLoader.Load(TestPacks.Folder("launch"))));

        WpfHost.Run(() => fixture.Run(new PackModule()));

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Registry.Contributions<ILaunchContributor>().Select(contributor => contributor.GetType()), Is.EqualTo(new[]
            {
                typeof(PackLauncherContributor), typeof(GuardHookContributor), typeof(StageOpeningContributor),
            }));
            Assert.That(fixture.Registry.Service<IPackStages>().StageFor("Walk"), Is.Not.Null);
            Assert.That(fixture.Registry.Contributions<MessageKindInfo>(), Is.EqualTo(new[] { StageMoveParticipant.Kind }));
            Assert.That(fixture.Registry.Contributions<IRefreshParticipant>().Select(participant => participant.Name), Does.Contain("pack stages"));
        });
    }

    [Test]
    public async Task Register_WithAPackWithoutALauncherLeavesLaunchesDirect()
    {
        PackManifest launch = ((PackBinding.Loaded)PackLoader.Load(TestPacks.Folder("launch"))).Manifest;
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture(new PackBinding.Loaded(launch with { Launcher = null })));

        WpfHost.Run(() => fixture.Run(new PackModule()));

        Assert.That(fixture.Registry.Contributions<ILaunchContributor>().OfType<PackLauncherContributor>(), Is.Empty);
    }

    [Test]
    public async Task RunAll_EveryModuleFindsItsServicesWithALoadedPack()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture(PackLoader.Load(TestPacks.Folder("launch"))));

        Assert.That(() => WpfHost.Run(fixture.RunAll), Throws.Nothing);
    }

    [Test]
    public async Task Contribute_OpensALaunchOnACardInAStageWithTheStageLine()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture(PackLoader.Load(TestPacks.Folder("launch")))
            .WithCard("walk-card", "Walk card"));

        StageOpeningContributor contributor = WpfHost.Run(() =>
        {
            Core.Settings.ISettingsStore settings = fixture.Registry.Service<Core.Settings.ISettingsStore>();
            settings.Write(settings.Read() with { Lanes = ["New", "Walk"] });
            fixture.Run(new PackModule());
            fixture.Board.Refresh();
            fixture.Board.Move("walk-card", "Walk");

            return fixture.Registry.Contributions<ILaunchContributor>().OfType<StageOpeningContributor>().Single();
        });

        LaunchDraft draft = new(new LaunchSpec("3f2b1c40-9d5e-4a10-8b77-2c9e1d4a55aa", LaunchMode.FirstRun, @"C:\bin\claude.exe",
            @"C:\work", "card", "Begin.", []), "walk-card", "0123456789abcdef0123456789abcdef");
        WpfHost.Run(() => contributor.Contribute(draft));

        Assert.That(draft.OpeningFacts.Single(), Does.StartWith("Stage: Walk. entry: ").And.Contain("walk.md"));
    }
}
