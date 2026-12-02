using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using Theseus.App.Controls;
using Theseus.App.ViewModels;
using Theseus.App.Views;
using Theseus.Model.Projects;
using Theseus.Tests.Conventions;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.Repository;

/// <summary>
/// The project tabs as WPF draws them (project-tabs-look-like-tabs; Nigel, 2026-11-28: "it does not look like a tab view,
/// it looks like a set of buttons, and the current one is not highlighted in any way"). In light, dark and high contrast
/// the open tab differs from a closed one in its fill, its words and its height, and joins the rule along the strip's
/// foot; each tab takes its own project's colour; and UI Automation hears a tab list whose open tab is selected.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ProjectTabLookTests
{
    private const string Purple = "#5E4BB0";
    private const string Green = "#2F7D32";

    private TestProjectsFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = TestProjectsFolder.Create();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [TestCase("StateColours.Light.xaml")]
    [TestCase("StateColours.Dark.xaml")]
    [TestCase("StateColours.HighContrast.xaml")]
    public void TheOpenTab_DiffersFromAClosedOne_InFillWordsAndHeight(string theme)
    {
        var strip = LaidOut(theme);
        var open = Tab(strip, TheseusProject);
        var closed = Tab(strip, BuildYourMarket);
        var band = Solid(((Border)strip.FindName("TabRow")).Background);

        Assert.Multiple(() =>
        {
            Assert.That(Drawn(open, band), Is.Not.EqualTo(Drawn(closed, band)), "fill");
            Assert.That(Drawn(open, band), Is.Not.EqualTo(band), "the open tab stands out from the band");
            Assert.That(Title(open).FontWeight, Is.EqualTo(FontWeights.SemiBold));
            Assert.That(Title(closed).FontWeight, Is.EqualTo(FontWeights.Normal));
            Assert.That(open.TranslatePoint(new Point(), strip).Y, Is.LessThan(closed.TranslatePoint(new Point(), strip).Y),
                "the open tab stands taller");
            Assert.That(Solid(Title(open).Foreground), Is.EqualTo(Colour(theme, "ProjectTabOpenTextBrush")));
            Assert.That(Solid(Title(closed).Foreground), Is.EqualTo(Colour(theme, "ProjectTabTextBrush")));
        });
    }

    [TestCase("StateColours.Light.xaml")]
    [TestCase("StateColours.Dark.xaml")]
    public void EachTab_IsFilledWithItsOwnProjectsColour_SolidWhenOpen(string theme)
    {
        var strip = LaidOut(theme);
        var open = Fill(Tab(strip, TheseusProject));
        var closed = Fill(Tab(strip, BuildYourMarket));

        Assert.Multiple(() =>
        {
            Assert.That((Solid(open.Background).ToString(), open.Opacity), Is.EqualTo(("#FF5E4BB0", 1.0)));
            Assert.That((Solid(closed.Background).ToString(), closed.Opacity), Is.EqualTo(("#FF2F7D32", 0.3)));
        });
    }

    [TestCase("StateColours.Light.xaml")]
    [TestCase("StateColours.Dark.xaml")]
    public void TheOpenTab_RunsIntoARuleOfItsColour_WithNoGapBelowIt(string theme)
    {
        var strip = LaidOut(theme);
        var open = Tab(strip, TheseusProject);
        var rule = (FrameworkElement)strip.FindName("OpenRule");
        var colour = (Border)strip.FindName("OpenRuleColour");
        var openFoot = open.TranslatePoint(new Point(0, open.ActualHeight), strip).Y;
        var ruleTop = rule.TranslatePoint(new Point(0, 0), strip).Y;

        Assert.Multiple(() =>
        {
            Assert.That(openFoot, Is.EqualTo(ruleTop).Within(0.5), "the open tab sits on the rule");
            Assert.That((Solid(colour.Background).ToString(), colour.Opacity), Is.EqualTo(("#FF5E4BB0", 1.0)));
        });
    }

    [Test]
    public void UnderAContrastTheme_TheOpenTabAndTheRule_TakeTheHighlightPair_AndNoProjectColourShows()
    {
        var strip = LaidOut("StateColours.HighContrast.xaml");
        var open = Tab(strip, TheseusProject);
        var frame = (Border)open.Template.FindName("Frame", open);

        Assert.Multiple(() =>
        {
            Assert.That(Solid(frame.Background), Is.EqualTo(SystemColors.HighlightColor));
            Assert.That(Solid(Title(open).Foreground), Is.EqualTo(SystemColors.HighlightTextColor));
            Assert.That(Fill(open).Opacity, Is.Zero);
            Assert.That(Fill(Tab(strip, BuildYourMarket)).Opacity, Is.Zero);
            Assert.That(((Border)strip.FindName("OpenRuleColour")).Opacity, Is.Zero);
        });
    }

    [Test]
    public void TheStrip_IsATabList_AndOnlyTheOpenTab_IsSelected()
    {
        var strip = LaidOut("StateColours.Light.xaml");
        var tabs = (ProjectTabList)strip.FindName("Tabs");
        var list = UIElementAutomationPeer.CreatePeerForElement(tabs);
        var items = list.GetChildren().OfType<ListBoxItemAutomationPeer>().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(list.GetAutomationControlType(), Is.EqualTo(AutomationControlType.Tab));
            Assert.That(list.GetName(), Is.EqualTo("Project tabs"));
            Assert.That(items.Select(item => item.GetAutomationControlType()), Is.All.EqualTo(AutomationControlType.TabItem));
            Assert.That(items.Select(item => (item.GetName(), ((ISelectionItemProvider)item).IsSelected)),
                Is.EquivalentTo(new[] { ("Theseus bootstrap", true), (TitleOf(BuildYourMarket), false) }));
        });
    }

    private ProjectTabStrip LaidOut(string theme)
    {
        WriteTheseus(_folder);
        WriteBuildYourMarket(_folder);
        var colours = new Dictionary<string, string> { [TheseusProject] = Purple, [BuildYourMarket] = Green };
        var tabs = ProjectTabViewModel.For(ProjectCatalog.Read(_folder.Folder), TheseusProject, _ => null, name => colours[name]);
        var strip = new ProjectTabStrip { DataContext = new TabStripContext(tabs), Width = 1400 };
        strip.Resources.MergedDictionaries.Add(LooseXaml.Dictionary("Themes", theme));

        strip.Measure(new Size(1400, 80));
        strip.Arrange(new Rect(0, 0, 1400, 80));
        strip.UpdateLayout();

        return strip;
    }

    private string TitleOf(string project) =>
        ProjectCatalog.Read(_folder.Folder).Single(reading => reading.Name == project).File!.Title;

    private static ListBoxItem Tab(ProjectTabStrip strip, string project) =>
        Descendants<ListBoxItem>(strip).Single(item => item.DataContext is ProjectTabViewModel tab && tab.Name == project);

    private static Border Fill(ListBoxItem tab) => (Border)tab.Template.FindName("Fill", tab);

    private static TextBlock Title(ListBoxItem tab) => (TextBlock)tab.Template.FindName("TabTitle", tab);

    // The tab's fill as the eye sees it: its colour layer at its opacity, over its frame, over the band.
    private static Color Drawn(ListBoxItem tab, Color band)
    {
        var frame = (Border)tab.Template.FindName("Frame", tab);
        var under = Theming.ThemeFiles.Over(Solid(frame.Background), band);
        var fill = Fill(tab);
        var colour = Solid(fill.Background);
        var alpha = (byte)Math.Round(colour.A * fill.Opacity);

        return Theming.ThemeFiles.Over(Color.FromArgb(alpha, colour.R, colour.G, colour.B), under);
    }

    private static Color Colour(string theme, string key) => Theming.ThemeFiles.Colours(theme)[key];

    private static Color Solid(Brush? brush) => (brush as SolidColorBrush)?.Color ?? Colors.Transparent;

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);

            if (child is T match)
            {
                yield return match;
            }

            foreach (var deeper in Descendants<T>(child))
            {
                yield return deeper;
            }
        }
    }
}
