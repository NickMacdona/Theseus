using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Theseus.App;
using Theseus.App.Features.Board;
using Theseus.App.ViewModels;
using Theseus.App.Views;
using Theseus.Core.Cards;
using Theseus.Core.Features;
using Theseus.Tests.Features;

namespace Theseus.Tests.Views;

/// <summary>
/// XAML only fails when it is loaded, so these load it: each extracted view on its own, and the
/// whole window over a shell built on a temp folder, laid out without being shown.
/// </summary>
[TestFixture]
[NonParallelizable]
public class ViewLoadingTests
{
    [Test]
    public void Host_IsAPlainApplicationSoTheRealStartupNeverRuns()
    {
        Type host = WpfHost.Run(() => Application.Current.GetType());

        Assert.That(host, Is.EqualTo(typeof(Application)),
            "the application's own class would run its startup under the test dispatcher");
    }

    [Test]
    public async Task Host_LeavesTheDataFolderTheProcessIsPointedAtUntouchedAfterBuildingTheWindow()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));

        WpfHost.Run(() =>
        {
            Open(fixture);
            WpfHost.Pump();
        });

        Assert.That(Environment.GetEnvironmentVariable(Theseus.Core.Abstractions.TheseusPaths.DataVariable),
            Is.EqualTo(TestProcess.DataDirectory));
        Assert.That(Directory.Exists(TestProcess.Root), Is.False,
            "the real startup would have created the data folder the environment names");
    }

    [Test]
    public void ApplicationXaml_DeclaresNothingButTheSharedDictionary()
    {
        string xaml = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "Theseus.App", "App.xaml"));

        Assert.That(xaml, Does.Contain("Source=\"Views/ApplicationResources.xaml\""));
        Assert.That(System.Text.RegularExpressions.Regex.Matches(xaml, "x:Key=|Source=").Count, Is.EqualTo(1),
            "a resource declared in App.xaml itself would be missing from the test host");
    }

    [Test]
    public void WatchBindingErrors_ReportsABindingToAPropertyThatIsNotThere()
    {
        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            TextBlock text = new() { DataContext = "a string has no such property" };
            text.SetBinding(TextBlock.TextProperty, new Binding("NoSuchProperty"));

            WpfHost.Layout(text, 100, 20);

            Assert.That(errors, Has.Some.Contain("NoSuchProperty"),
                "the other tests assert this list is empty, which only means something if it can fill");
        });
    }

    [Test]
    public void SharedStyles_LoadsWithEveryStyleTheViewsAskFor()
    {
        WpfHost.Run(() =>
        {
            ResourceDictionary styles = new() { Source = new Uri("/Theseus;component/Views/SharedStyles.xaml", UriKind.Relative) };

            Assert.That(styles.Keys.Cast<object>(), Is.EquivalentTo(new object[]
            {
                "CommandGlyph", "MenuGlyph", "FieldLabel", "FieldHint", "CommandButton", "ChipButton",
            }));
        });
    }

    [Test]
    public void Application_OffersTheSharedStylesToEveryView()
    {
        WpfHost.Run(() =>
        {
            Assert.That(Application.Current.TryFindResource("CommandButton"), Is.InstanceOf<Style>());
            Assert.That(Application.Current.TryFindResource("FieldLabel"), Is.InstanceOf<Style>());
        });
    }

    [Test]
    public void CardTemplate_LoadsItsThreeTemplates()
    {
        WpfHost.Run(() =>
        {
            CardTemplate dictionary = new();

            Assert.That(dictionary["CardTemplate"], Is.InstanceOf<DataTemplate>());
            Assert.That(dictionary["JiraKeyTemplate"], Is.InstanceOf<DataTemplate>());
            Assert.That(dictionary["PullRequestTemplate"], Is.InstanceOf<DataTemplate>());
        });
    }

    [Test]
    public void BoardResources_LoadsATemplateForTheLiveSessionsPanel()
    {
        WpfHost.Run(() =>
        {
            BoardResources dictionary = new();

            Assert.That(dictionary[new DataTemplateKey(typeof(LiveSessionsPanelViewModel))], Is.InstanceOf<DataTemplate>());
        });
    }

    [Test]
    public async Task SessionsPanel_BuildsItsTreeOverItsOwnViewModel()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());

        WpfHost.Run(() =>
        {
            SessionsPanel panel = new()
            {
                DataContext = new LiveSessionsPanelViewModel(fixture.Shell.Sessions, fixture.Shell.ToggleSessionsPanelCommand),
            };

            WpfHost.Layout(panel, 280, 600);

            Assert.That(WpfHost.VisibleText(panel), Does.Contain("Live sessions"));
        });
    }

    [Test]
    public async Task SessionsPanel_DrawsARowForALiveSession()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            fixture.Shell.Sessions.Sessions.Add(new LiveSessionViewModel(
                new Theseus.Core.Sessions.LiveSession(4242, "session-1", fixture.Root, "sample session", "idle", "cli",
                    DateTimeOffset.UnixEpoch)));
            SessionsPanel panel = new()
            {
                DataContext = new LiveSessionsPanelViewModel(fixture.Shell.Sessions, fixture.Shell.ToggleSessionsPanelCommand),
            };

            WpfHost.Layout(panel, 280, 600);

            Assert.That(WpfHost.VisibleText(panel), Does.Contain("sample session").And.Contain(fixture.Root));
            Assert.That(errors, Has.None.Contain("LiveSessionViewModel"));
        });
    }

    [Test]
    public async Task DetailDrawer_BuildsItsTreeOverTheShell()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));

        WpfHost.Run(() =>
        {
            fixture.Shell.Refresh();
            fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("card-one"));
            DetailDrawer drawer = new() { DataContext = fixture.Shell };

            WpfHost.Layout(drawer, 480, 760);

            Assert.That(WpfHost.VisibleText(drawer), Does.Contain("card-one").And.Contain("Handover notes"));
        });
    }

    [Test]
    public async Task SidePanel_BuildsItsTreeOverAShellWithNothingRegistered()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());

        WpfHost.Run(() =>
        {
            fixture.Shell.IsSessionsPanelOpen = true;
            SidePanel panel = new() { DataContext = fixture.Shell };

            WpfHost.Layout(panel, 300, 600);

            Assert.That(WpfHost.Descendants<ListBox>(panel).Single().Visibility, Is.EqualTo(Visibility.Collapsed));
        });
    }

    [Test]
    public async Task MainWindow_ShowsACardAndTheLiveSessionsPanelWithNoTabsWhenNoFeatureAddsAnything()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            FrameworkElement root = Open(fixture);

            IReadOnlyList<string> text = WpfHost.VisibleText(root);

            Assert.That(text, Does.Contain("Card one"), "the card template was found and built");
            Assert.That(text, Does.Contain("Live sessions"), "the registered panel was drawn through its template");
            Assert.That(text, Does.Contain("not started today"));
            Assert.That(WpfHost.Descendants<SidePanel>(root).Single().ActualWidth, Is.EqualTo(296),
                "the side area keeps the width it had before panels were registered");
            Assert.That(WpfHost.Descendants<ListBox>(WpfHost.Descendants<SidePanel>(root).Single()).Single().Visibility,
                Is.EqualTo(Visibility.Collapsed), "one panel needs no tab strip");
            Assert.That(WpfHost.Descendants<DetailDrawer>(root).Single().ActualWidth, Is.Zero, "the drawer starts closed");
            Assert.That(errors, Is.Empty);
        });
    }

    [Test]
    public async Task MainWindow_DrawsABadgeAndALineThroughTheTemplatesAFeatureSupplies()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();
            FrameworkElement root = Open(fixture);

            fixture.Facets.Set("card-one", CardFacet.Badge("sample.badge", 1, new SampleBadge("badge text")));
            fixture.Facets.Set("card-one", CardFacet.Line("sample.line", 1, new SampleLine("line text")));
            fixture.Presenter.Sync("card-one");
            WpfHost.Layout(root);

            IReadOnlyList<string> text = WpfHost.VisibleText(root);

            Assert.That(text, Does.Contain("badge: badge text"));
            Assert.That(text, Does.Contain("line: line text"));
            Assert.That(text.ToList().IndexOf("line: line text"), Is.GreaterThan(text.ToList().IndexOf("Card one")),
                "a line sits under the title");
            Assert.That(errors, Is.Empty);
        });
    }

    [Test]
    public async Task MainWindow_KeepsABadgeOnACardWhoseViewModelARefreshReplaced()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));

        WpfHost.Run(() =>
        {
            using IDisposable templates = Templates();
            FrameworkElement root = Open(fixture);
            fixture.Facets.Set("card-one", CardFacet.Badge("sample.badge", 1, new SampleBadge("kept")));
            fixture.Presenter.Sync("card-one");
            WorkstreamCardViewModel before = fixture.Board.Card("card-one")!;

            fixture.Board.ShowArchived = true;
            fixture.Board.ShowArchived = false;
            WpfHost.Layout(root);

            Assert.That(fixture.Board.Card("card-one"), Is.Not.SameAs(before));
            Assert.That(WpfHost.VisibleText(root), Does.Contain("badge: kept"));
        });
    }

    [Test]
    public async Task MainWindow_ShowsATabStripAndSwitchesPanelsWhenAFeatureRegistersOne()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();
            FrameworkElement root = Open(fixture, new SampleModule());
            SidePanel side = WpfHost.Descendants<SidePanel>(root).Single();
            ListBox tabs = WpfHost.Descendants<ListBox>(side).Single();

            Assert.That(tabs.Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(WpfHost.VisibleText(tabs), Is.EqualTo(new[] { "Live sessions", "Sample" }));
            Assert.That(WpfHost.VisibleText(side), Does.Not.Contain("panel: sample panel"));

            tabs.SelectedIndex = 1;
            WpfHost.Layout(root);

            Assert.That(fixture.Shell.Regions.SidePanels.Selected!.Title, Is.EqualTo("Sample"));
            Assert.That(WpfHost.VisibleText(side), Does.Contain("panel: sample panel"));
            Assert.That(errors, Is.Empty);
        });
    }

    [Test]
    public async Task MainWindow_ShowsRegisteredDrawerSectionsUnderTheDrawersOwnContent()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("card-one", "Card one"));

        WpfHost.Run(() =>
        {
            IReadOnlyList<string> errors = WpfHost.WatchBindingErrors();
            using IDisposable templates = Templates();
            FrameworkElement root = Open(fixture, new SampleModule());

            fixture.Shell.SelectCardCommand.Execute(fixture.Board.Card("card-one"));
            WpfHost.Layout(root);

            List<string> text = [.. WpfHost.VisibleText(WpfHost.Descendants<DetailDrawer>(root).Single())];

            Assert.That(text, Does.Contain("Sample section"));
            Assert.That(text, Does.Contain("section: sample section"));
            Assert.That(text.IndexOf("Sample section"), Is.GreaterThan(text.IndexOf("Runs")));
            Assert.That(errors, Is.Empty);
        });
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);

        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Theseus.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("Theseus.slnx was not found above the test output folder.");
    }

    /// <summary>Builds the window over the fixture's shell the way startup does, and lays it out unshown.</summary>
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

    /// <summary>The templates a feature would ship in its resource dictionary, for the sample types below.</summary>
    private static IDisposable Templates()
    {
        ResourceDictionary dictionary = new();

        Add(dictionary, typeof(SampleBadge), "badge: {0}");
        Add(dictionary, typeof(SampleLine), "line: {0}");
        Add(dictionary, typeof(SamplePanel), "panel: {0}");
        Add(dictionary, typeof(SampleSection), "section: {0}");

        Application.Current.Resources.MergedDictionaries.Add(dictionary);

        return new Removal(dictionary);
    }

    private static void Add(ResourceDictionary dictionary, Type type, string format)
    {
        FrameworkElementFactory text = new(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding("Text") { StringFormat = format });

        dictionary.Add(new DataTemplateKey(type), new DataTemplate(type) { VisualTree = text });
    }

    private sealed class Removal(ResourceDictionary dictionary) : IDisposable
    {
        public void Dispose() => Application.Current.Resources.MergedDictionaries.Remove(dictionary);
    }

    private sealed record SampleBadge(string Text);

    private sealed record SampleLine(string Text);

    private sealed record SamplePanel(string Text);

    private sealed record SampleSection(string Text);

    private sealed class SampleModule : IFeatureModule
    {
        public string Name => "Sample";

        public void Register(FeatureRegistry registry)
        {
            registry.Add(new PanelRegistration("Sample", 10, new SamplePanel("sample panel")));
            registry.Add(new DrawerSectionRegistration("Sample section", 10, new SampleSection("sample section")));
        }
    }
}
