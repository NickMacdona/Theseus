using System.Windows;
using System.Windows.Controls;
using Theseus.App;
using Theseus.App.Features.Stream;
using Theseus.App.Views;
using Theseus.Core.Cards;
using Theseus.Core.Features;
using Theseus.Core.Launching;
using Theseus.Core.Refresh;
using Theseus.Core.Streams;
using Theseus.Tests.Features;
using Theseus.Tests.Views;

namespace Theseus.Tests.Streams;

/// <summary>The feature's templates and registrations, loaded on the shared STA host and laid out unshown.</summary>
[TestFixture]
[NonParallelizable]
public class StreamViewTests
{
    [Test]
    public void StreamResources_HasATemplateForEveryViewModelTheFeatureShows()
    {
        WpfHost.Run(() =>
        {
            StreamResources dictionary = new();

            foreach (Type type in new[]
                     {
                         typeof(StreamBadge), typeof(StreamSectionViewModel), typeof(OrphanWorktreesViewModel), typeof(StreamProblemViewModel),
                     })
            {
                Assert.That(dictionary[new DataTemplateKey(type)], Is.InstanceOf<DataTemplate>(), type.Name);
            }
        });
    }

    [Test]
    public async Task Register_IsInertAndAddsNothingWhenTheFoldersAreNotSet()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());

        WpfHost.Run(() => fixture.Run(new StreamModule()));

        Assert.That(fixture.Registry.Contributions<ILaunchContributor>(), Is.Empty);
        Assert.That(fixture.Registry.Contributions<DrawerSectionRegistration>(), Is.Empty);
        Assert.That(fixture.Registry.Contributions<IRefreshParticipant>().OfType<StreamStatusParticipant>(), Is.Empty);
    }

    [Test]
    public async Task Register_ShowsTheProblemWhenAFolderIsMissing()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        await WriteSettingsAsync(fixture, Path.Combine(fixture.Root, "no-such-worktrees"), fixture.Root);

        WpfHost.Run(() => fixture.Run(new StreamModule()));

        DrawerSectionRegistration section = fixture.Registry.Contributions<DrawerSectionRegistration>().Single();
        Assert.That(((StreamProblemViewModel)section.ViewModel).Text, Does.Contain("no-such-worktrees").And.Contain("does not exist"));
        Assert.That(fixture.Registry.Contributions<ILaunchContributor>(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task MainWindow_DrawsTheStreamSectionTheOrphanPanelAndTheBranchChip()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));
        string worktrees = Path.Combine(fixture.Root, "worktrees");
        string clones = Path.Combine(fixture.Root, "clones");
        Directory.CreateDirectory(worktrees);
        Directory.CreateDirectory(Path.Combine(clones, "sample-repo", ".git"));
        await WriteSettingsAsync(fixture, worktrees, clones);

        if (GitLocator.Find(Environment.GetEnvironmentVariable("PATH")) is null)
        {
            Assert.Inconclusive("git is not on the path, so the feature registers inert.");
        }

        FrameworkElement root = WpfHost.Run(() => Open(fixture, new StreamModule()));
        StreamSectionViewModel section = (StreamSectionViewModel)fixture.Registry.Contributions<DrawerSectionRegistration>().Single().ViewModel;

        IReadOnlyList<string> errors = WpfHost.Run(() =>
        {
            IReadOnlyList<string> watched = WpfHost.WatchBindingErrors();
            fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("card-one"));

            return watched;
        });

        WpfHost.Run(() =>
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(20);

            while (section.Repos.Count == 0 && DateTime.UtcNow < deadline)
            {
                WpfHost.Pump();
                Thread.Sleep(10);
            }


            fixture.Facets.Set("card-one", CardFacet.Badge(StreamFacets.Slot, StreamFacets.Order,
                new StreamBadge("sample/card-one", BranchesDiffer: true, HasChanges: true, HasProblem: false, "sample-repo: on another branch")));
            fixture.Presenter.Sync("card-one");
            WpfHost.Layout(root);

            List<string> drawer = [.. WpfHost.VisibleText(WpfHost.Descendants<DetailDrawer>(root).Single())];
            Assert.That(drawer, Does.Contain("Stream"));
            Assert.That(drawer, Does.Contain("Make worktrees"));
            Assert.That(drawer, Does.Contain("sample-repo"));
            Assert.That(section.Branch, Is.EqualTo("sample/card-one"));
            Assert.That(WpfHost.VisibleText(root), Does.Contain("sample/card-one - branches differ"));

            ListBox tabs = WpfHost.Descendants<ListBox>(WpfHost.Descendants<SidePanel>(root).Single()).Single();
            tabs.SelectedIndex = tabs.Items.Count - 1;
            WpfHost.Layout(root);
            Assert.That(WpfHost.VisibleText(WpfHost.Descendants<SidePanel>(root).Single()), Does.Contain("Orphaned worktrees"));
            Assert.That(errors, Is.Empty);
        });
    }

    private static Task WriteSettingsAsync(ShellFixture fixture, string worktrees, string clones) =>
        fixture.Registry.Service<IFeatureSettings>().WriteAsync(StreamSettings.FeatureName,
            new StreamSettings { WorktreesDirectory = worktrees, ClonesDirectory = clones, BranchPrefix = "sample/" }, CancellationToken.None);

    private static FrameworkElement Open(ShellFixture fixture, params IFeatureModule[] modules)
    {
        fixture.Run(modules);

        foreach (ResourceDictionary dictionary in fixture.Registry.Contributions<ResourceDictionary>())
        {
            Application.Current.Resources.MergedDictionaries.Add(dictionary);
        }

        fixture.Shell.IsSessionsPanelOpen = true;
        fixture.Shell.Refresh();

        MainWindow window = new() { DataContext = fixture.Shell };
        FrameworkElement root = (FrameworkElement)window.Content;

        WpfHost.Layout(root);

        return root;
    }
}
