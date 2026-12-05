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
using Theseus.Infrastructure.Persistence.Projects;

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
        ProjectTabStrip strip = LaidOut(theme);
        ListBoxItem open = Tab(strip, TheseusProject);
        ListBoxItem closed = Tab(strip, BuildYourMarket);
        Color band = Solid(((Border)strip.FindName("TabRow")).Background);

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
        ProjectTabStrip strip = LaidOut(theme);
        Border open = Fill(Tab(strip, TheseusProject));
        Border closed = Fill(Tab(strip, BuildYourMarket));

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
        ProjectTabStrip strip = LaidOut(theme);
        ListBoxItem open = Tab(strip, TheseusProject);
        FrameworkElement rule = (FrameworkElement)strip.FindName("OpenRule");
        Border colour = (Border)strip.FindName("OpenRuleColour");
        double openFoot = open.TranslatePoint(new Point(0, open.ActualHeight), strip).Y;
        double ruleTop = rule.TranslatePoint(new Point(0, 0), strip).Y;

        Assert.Multiple(() =>
        {
            Assert.That(openFoot, Is.EqualTo(ruleTop).Within(0.5), "the open tab sits on the rule");
            Assert.That((Solid(colour.Background).ToString(), colour.Opacity), Is.EqualTo(("#FF5E4BB0", 1.0)));
        });
    }

    [Test]
    public void UnderAContrastTheme_TheOpenTabAndTheRule_TakeTheHighlightPair_AndNoProjectColourShows()
    {
        ProjectTabStrip strip = LaidOut("StateColours.HighContrast.xaml");
        ListBoxItem open = Tab(strip, TheseusProject);
        Border frame = (Border)open.Template.FindName("Frame", open);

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
        ProjectTabStrip strip = LaidOut("StateColours.Light.xaml");
        ProjectTabList tabs = (ProjectTabList)strip.FindName("Tabs");
        AutomationPeer list = UIElementAutomationPeer.CreatePeerForElement(tabs);
        List<ListBoxItemAutomationPeer> items = list.GetChildren().OfType<ListBoxItemAutomationPeer>().ToList();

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
        Dictionary<string, string> colours = new Dictionary<string, string> { [TheseusProject] = Purple, [BuildYourMarket] = Green };
        IReadOnlyList<ProjectTabViewModel> tabs = ProjectTabViewModel.For(new ProjectFileRepository().ReadAll(_folder.Folder), TheseusProject, _ => null, name => colours[name]);
        ProjectTabStrip strip = new ProjectTabStrip { DataContext = new TabStripContext(tabs), Width = 1400 };
        strip.Resources.MergedDictionaries.Add(LooseXaml.Dictionary("Themes", theme));

        strip.Measure(new Size(1400, 80));
        strip.Arrange(new Rect(0, 0, 1400, 80));
        strip.UpdateLayout();

        return strip;
    }

    private string TitleOf(string project) =>
        new ProjectFileRepository().ReadAll(_folder.Folder).Single(reading => reading.Name == project).File!.Title;

    private static ListBoxItem Tab(ProjectTabStrip strip, string project) =>
        Descendants<ListBoxItem>(strip).Single(item => item.DataContext is ProjectTabViewModel tab && tab.Name == project);

    private static Border Fill(ListBoxItem tab) => (Border)tab.Template.FindName("Fill", tab);

    private static TextBlock Title(ListBoxItem tab) => (TextBlock)tab.Template.FindName("TabTitle", tab);

    // The tab's fill as the eye sees it: its colour layer at its opacity, over its frame, over the band.
    private static Color Drawn(ListBoxItem tab, Color band)
    {
        Border frame = (Border)tab.Template.FindName("Frame", tab);
        Color under = Theming.ThemeFiles.Over(Solid(frame.Background), band);
        Border fill = Fill(tab);
        Color colour = Solid(fill.Background);
        byte alpha = (byte)Math.Round(colour.A * fill.Opacity);

        return Theming.ThemeFiles.Over(Color.FromArgb(alpha, colour.R, colour.G, colour.B), under);
    }

    private static Color Colour(string theme, string key) => Theming.ThemeFiles.Colours(theme)[key];

    private static Color Solid(Brush? brush) => (brush as SolidColorBrush)?.Color ?? Colors.Transparent;

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T deeper in Descendants<T>(child))
            {
                yield return deeper;
            }
        }
    }
}
