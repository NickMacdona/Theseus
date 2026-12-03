using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using Theseus.App;
using Theseus.App.ViewModels;
using Theseus.App.Views;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;
using Theseus.Tests.ViewModels;
using static Theseus.Tests.Projects.ProjectViewFixtures;
using static Theseus.Tests.Projects.ScaleFixtures;

namespace Theseus.Tests.Repository;

/// <summary>
/// The project view over a project of 35 objectives and no workstreams, laid out as WPF lays it out (project-view-scale,
/// 2026-11-24: "a very big banner of objectives and cant scroll or take any actions"). No test moves keyboard focus or
/// needs a UI Automation client listening: peers are made directly, as CI can (BASELINE section 8).
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ProjectViewScaleLayoutTests
{
    private const double Width = 1400;
    private const double Height = 900;

    private TestProjectsFolder _folder = null!;
    private ProjectViews _views = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = TestProjectsFolder.Create();
        _views = new ProjectViews(_folder);
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    private ProjectViewModel LargeView() => _views.Large();

    private static ProjectView LaidOut(ProjectView control, double height = Height)
    {
        control.Width = Width;
        control.Height = height;
        control.Measure(new Size(Width, height));
        control.Arrange(new Rect(0, 0, Width, height));
        control.UpdateLayout();

        return control;
    }

    [Test]
    public void InAShortWindow_TheSummaryScrollsWithinItsShare_AndTheWorkStillShows()
    {
        const double Short = 400;
        ProjectView control = LaidOut(new ProjectView { DataContext = LargeView() }, Short);
        ScrollViewer scroller = Named<ScrollViewer>(control, "WhereScroller");

        Assert.That(scroller.ActualHeight, Is.LessThanOrEqualTo(WhereShare.MaxHeight(Short) + 0.5));
        Assert.That(scroller.ScrollableHeight, Is.GreaterThan(0), "the summary is taller than its share here, so it scrolls");
        Assert.That(Named<ScrollViewer>(control, "Flow").ActualHeight, Is.GreaterThan(0), "the work is still on the page");
    }

    private static T Named<T>(DependencyObject root, string name) where T : FrameworkElement =>
        Descendants<T>(root).First(element => element.Name == name);

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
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

    [Test]
    public void ALargeProject_KeepsTheSummaryWithinItsShare_AndLeavesTheWorkRoomToScroll()
    {
        ProjectView control = LaidOut(new ProjectView { DataContext = LargeView() });
        Border where = Named<Border>(control, "Where");
        ScrollViewer flow = Named<ScrollViewer>(control, "Flow");

        Assert.That(where.ActualHeight, Is.LessThanOrEqualTo(Height * WhereShare.Share + 1), "the summary takes no more than its share");
        Assert.That(flow.ActualHeight, Is.GreaterThan(Height / 3), "the work keeps room under the summary and toolbar");
        Assert.That(flow.ScrollableHeight, Is.GreaterThan(0), "35 objectives are more than a window, and the page scrolls to them");
    }

    [Test]
    public void TheBand_ShowsAFewLines_ThenAndMore()
    {
        ProjectViewModel view = LargeView();
        ProjectView control = LaidOut(new ProjectView { DataContext = view });
        Button more = Named<Button>(control, "MoreWaits");

        Assert.That(Named<ItemsControl>(control, "WaitItems").Items, Has.Count.EqualTo(ProjectViewModel.ShownWaitsLimit));
        Assert.That((more.Visibility, view.MoreWaitsText), Is.EqualTo((Visibility.Visible, $"and {Yours - ProjectViewModel.ShownWaitsLimit} more")));
        Assert.That(more.Command.CanExecute(null), Is.True);
    }

    [Test]
    public void AndMore_IsNotShown_WhenEveryLineFits()
    {
        WriteBuildYourMarket(_folder);
        ProjectView control = LaidOut(new ProjectView { DataContext = _views.BuildYourMarket() });

        Assert.That(Named<Button>(control, "MoreWaits").Visibility, Is.EqualTo(Visibility.Collapsed));
    }

    [Test]
    public void TheLeadsLine_SitsUnderTheBand_SayingWhatTheLeadPlans()
    {
        ProjectView control = LaidOut(new ProjectView { DataContext = LargeView() });
        TextBlock line = Named<TextBlock>(control, "LeadWaitsLine");

        Assert.That((line.Visibility, line.Text), Is.EqualTo((Visibility.Visible, "Waits on the lead, large-lead: 35 objectives have no workstream yet.")));
    }

    [Test]
    public void AnotherProjectsTab_ShowsItsOwnWorkAndCounts_ToAnAutomationReadToo()
    {
        WriteBuildYourMarket(_folder);
        ProjectViewModel bym = _views.BuildYourMarket(_views.BuildYourMarket());
        ProjectView control = LaidOut(new ProjectView { DataContext = bym });
        AutomationPeer counts = UIElementAutomationPeer.CreatePeerForElement(Named<ItemsControl>(control, "Counts"));
        AutomationPeer rounds = UIElementAutomationPeer.CreatePeerForElement(Named<ItemsControl>(control, "RootList"));
        Assert.That(rounds.GetChildren(), Is.Not.Empty, "BuildYourMarket's rounds are read first");

        ProjectViewModel large = LargeView();
        control.DataContext = large;
        LaidOut(control);
        control.ForgetAutomationChildren();

        Assert.That(Descendants<FrameworkElement>(Named<ItemsControl>(control, "RootList")).Select(element => element.DataContext).OfType<RoundViewModel>(),
            Is.Empty, "no BuildYourMarket round is drawn behind the large project's tab");
        Assert.That(rounds.GetChildren() ?? [], Is.Empty);
        Assert.That(counts.GetChildren().OfType<ItemAutomationPeer>().Select(peer => ((StateCountViewModel)peer.Item).Text),
            Is.EqualTo(large.Counts.Select(chip => chip.Text)));
    }

    [Test]
    public void TheWaitsWindow_ListsTodaysQuestions_LaterFolded_ThenOthers_AndCloses()
    {
        ProjectViewModel view = LargeView();
        WaitsViewModel? opened = null;
        view.AllWaitsRequested += (_, list) => opened = list;

        view.ShowAllWaitsCommand.Execute(null);
        Window window = Theseus.Tests.Windows.DialogHost.Open(new WaitsWindow(opened!));

        Assert.That(((ItemsControl)window.FindName("Today")).Items, Has.Count.EqualTo(Yours));
        Assert.That(((ItemsControl)window.FindName("Later")).Visibility, Is.Not.EqualTo(Visibility.Visible), "Later is folded");
        Assert.That(((ItemsControl)window.FindName("Later")).Items, Has.Count.EqualTo(view.Phases.Sum(phase => phase.Held.Count)));
        Assert.That(((ItemsControl)window.FindName("Others")).Items, Has.Count.EqualTo(view.OtherWaits.Count));
        Assert.That(window.FindName("CommandBar"), Is.Null, "no command bar over ticked rows (1.6b)");
        Assert.That(((Button)window.FindName("CloseButton")).IsCancel, Is.True);
        window.Close();
    }

    [Test]
    public void TheOthersLine_SaysWhomTheyAreOn_WithRespond()
    {
        ProjectView control = LaidOut(new ProjectView { DataContext = LargeView() });

        Assert.That(Named<TextBlock>(control, "OthersText").Text, Is.EqualTo($"Waits on others: 2, on {Team} and {LegacyTeam}."));
        Assert.That(Named<Button>(control, "RespondToOthers").Command.CanExecute(null), Is.True);
    }
}
