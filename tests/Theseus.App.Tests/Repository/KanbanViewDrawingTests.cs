using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Theseus.App.ViewModels;
using Theseus.App.Views;
using Theseus.Model.Domain;
using Theseus.Model.Kanban;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;
using Theseus.Tests.ViewModels;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.Repository;

/// <summary>
/// The kanban as WPF draws it: the filter bar, cards hidden by the filter, and cards and rows that stand as plain frames
/// until they come near the view (projects-kanban spec AC 23, 24, 26).
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class KanbanViewDrawingTests
{
    // An icon font's glyph is drawn taller than its line box, so its box needs this much room above it.
    private const double IconClearance = 8;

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

    [Test]
    public void TheFilterBar_HasShowAll_RunningOnly_AToggleNamedForEachKind_AndTheThreeCardSizes()
    {
        (KanbanView? view, KanbanViewModel? kanban) = LaidOut();
        FrameworkElement bar = (FrameworkElement)view.FindName("FilterBar");
        List<ToggleButton> toggles = Descendants<ToggleButton>(bar).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(toggles.Select(toggle => toggle.Content), Is.EqualTo(new object[] { kanban.ShowAllLabel, kanban.RunningOnlyLabel }
                .Concat(kanban.KindFilters.Select(kind => kind.Label)).Concat(["Collapsed", "Expanded", "All details"])));
            Assert.That(toggles.Select(AutomationProperties.GetName), Has.None.Empty);
            Assert.That(toggles.All(toggle => toggle.Focusable && toggle.IsTabStop), Is.True, "every toggle is reached by Tab");
            Assert.That(toggles[0].IsChecked, Is.True, "Show all is on while nothing is filtered");
        });
    }

    [Test]
    public void AKindToggle_HidesEveryOtherKindsCard_AndShowAllBringsThemBack()
    {
        // Wide and tall enough that every card is drawn in full.
        (KanbanView? view, KanbanViewModel? kanban) = LaidOut(width: 2600, height: 4000);
        List<KanbanCardViewModel> open = kanban.Cards.Where(card => IsOpen(kanban, card)).ToList();
        KanbanKindFilterViewModel kind = kanban.KindFilters.First(each => open.Any(card => card.Kind == each.Kind) && open.Any(card => card.Kind != each.Kind));
        ToggleButton toggle = Descendants<ToggleButton>((FrameworkElement)view.FindName("FilterBar")).Single(each => each.DataContext == kind);

        toggle.IsChecked = true;
        Lay(view);
        Assert.That(DrawnCards(view).Where(frame => Shows(frame, view)).Select(frame => ((KanbanCardViewModel)frame.DataContext).Kind).Distinct(),
            Is.EqualTo(new[] { kind.Kind }));

        Descendants<ToggleButton>((FrameworkElement)view.FindName("FilterBar")).First().IsChecked = true;
        Lay(view);

        Assert.That(DrawnCards(view).Count(frame => Shows(frame, view)), Is.EqualTo(kanban.Cards.Count(card => card.IsRealised && IsOpen(kanban, card))));
    }

    [Test]
    public void ACollapsedColumn_StillCollapses_WithAFilterOn()
    {
        (KanbanView? view, KanbanViewModel? kanban) = LaidOut();
        kanban.RunningOnly = true;
        KanbanColumnViewModel spec = kanban.Columns.Single(column => column.Name == "Spec");

        spec.ToggleCommand.Execute(null);
        Lay(view);

        Assert.That(Descendants<Button>(view).Single(button => button.Name == "CollapsedIcon" && button.DataContext == spec).Visibility,
            Is.EqualTo(Visibility.Visible));
    }

    [Test]
    public void ACollapsedColumnsHeader_FitsItsIconNameAndCount_BelowItsColouredBand()
    {
        (KanbanView? view, KanbanViewModel? kanban) = LaidOut();
        KanbanColumnViewModel spec = kanban.Columns.Single(column => column.Name == "Spec");
        spec.ToggleCommand.Execute(null);
        Lay(view);

        Border stripe = Descendants<Border>(view).Single(border => border.Name == "StageStripe" && border.DataContext == spec);
        Grid header = (Grid)VisualTreeHelper.GetParent(stripe);
        Button collapsed = Descendants<Button>(header).Single(button => button.Name == "CollapsedIcon");
        double bandBottom = stripe.TranslatePoint(new Point(0, stripe.ActualHeight), header).Y;
        FrameworkElement content = (FrameworkElement)collapsed.Content;
        double top = content.TranslatePoint(new Point(0, 0), header).Y;

        Assert.Multiple(() =>
        {
            Assert.That(top - bandBottom, Is.GreaterThanOrEqualTo(IconClearance), "the icon's drawing clears the band");
            Assert.That(top + content.ActualHeight, Is.LessThanOrEqualTo(header.ActualHeight), "the count ends inside the header");
        });
    }

    [Test]
    public void ACardsCollapsedButton_LeavesItsTitleLine_AndAllDetailsShowsItsDetails()
    {
        (KanbanView? view, KanbanViewModel? kanban) = LaidOut();
        Border frame = DrawnCards(view).First();
        KanbanCardViewModel card = (KanbanCardViewModel)frame.DataContext;

        Descendants<ToggleButton>(frame).Single(toggle => toggle.Name == "CardCollapsed").IsChecked = true;
        Lay(view);

        Assert.That(card.Size, Is.EqualTo(KanbanCardSize.Collapsed));
        Assert.That(Named<FrameworkElement>(frame, "CollapsedTitle").Visibility, Is.EqualTo(Visibility.Visible));
        Assert.That(Named<FrameworkElement>(frame, "CardFace").Visibility, Is.EqualTo(Visibility.Collapsed));

        Descendants<ToggleButton>(frame).Single(toggle => toggle.Name == "CardAllDetails").IsChecked = true;
        Lay(view);

        Assert.That(Named<FrameworkElement>(frame, "CardDetails").Visibility, Is.EqualTo(Visibility.Visible));
        Assert.That(Named<FrameworkElement>(frame, "CollapsedTitle").Visibility, Is.EqualTo(Visibility.Collapsed));
        Assert.That(kanban.Cards.Count(each => each.Size != KanbanCardSize.Expanded), Is.EqualTo(1), "one card at a time");
    }

    [Test]
    public void ACardsSizeButtons_DrawTheirIconsInTheIconFont()
    {
        (KanbanView? view, KanbanViewModel? _) = LaidOut();
        Border frame = DrawnCards(view).First();
        FontFamily icons = (FontFamily)view.FindResource("SymbolThemeFontFamily");

        Assert.That(new[] { "CardCollapsed", "CardExpanded", "CardAllDetails" }.Select(name => Named<ToggleButton>(frame, name).FontFamily),
            Is.All.EqualTo(icons));
    }

    [Test]
    public void CardsFarFromTheView_AreFramesUntilScrolledTo_ThenDrawnInFull()
    {
        (KanbanView? view, KanbanViewModel? kanban) = LaidOut(height: 300, width: 700);
        ScrollViewer body = (ScrollViewer)view.FindName("Body");
        int undrawn = kanban.Cards.Count(card => !card.IsRealised);
        Assume.That(undrawn, Is.GreaterThan(0), "some cards out of reach of a small view");

        body.ScrollToBottom();
        body.ScrollToRightEnd();
        Lay(view);
        body.ScrollToTop();
        body.ScrollToLeftEnd();
        Lay(view);

        Assert.That(kanban.Cards.Count(card => !card.IsRealised), Is.LessThan(undrawn));
    }

    [Test]
    public void ArrowDown_ReachesACardNotYetDrawn_AndDrawsIt()
    {
        (KanbanView? view, KanbanViewModel? kanban) = LaidOut(height: 300);
        KanbanCellViewModel? cell = kanban.Rows.SelectMany(row => row.Cells).FirstOrDefault(each => each.Column.IsOpen && each.Cards.Count > 1
            && each.Cards[0].IsRealised && !each.Cards[^1].IsRealised);
        Assume.That(cell, Is.Not.Null, "a cell whose first card is drawn and whose last is not");
        HwndSource source = new HwndSource(new HwndSourceParameters("kanban-drawing-test")) { RootVisual = view };

        try
        {
            Lay(view);
            int at = cell!.Cards.Count - 2;
            Border frame = DrawnCards(view).Single(each => each.DataContext == cell.Cards[0]);

            for (int step = 0; step <= at; step++)
            {
                frame.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Down) { RoutedEvent = UIElement.PreviewKeyDownEvent });
                frame = DrawnCards(view).Single(each => each.DataContext == cell.Cards[step + 1]);
            }

            Assert.That(cell.Cards[^1].IsRealised, Is.True);
        }
        finally
        {
            source.RootVisual = null;
            source.Dispose();
        }
    }

    private static bool Shows(FrameworkElement element, DependencyObject root)
    {
        for (DependencyObject? at = element; at is not null && at != root; at = VisualTreeHelper.GetParent(at))
        {
            if (at is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsOpen(KanbanViewModel kanban, KanbanCardViewModel card) =>
        kanban.Columns.Single(column => column.Column == card.Column).IsOpen;

    private (KanbanView View, KanbanViewModel Kanban) LaidOut(double width = 1000, double height = 800)
    {
        KanbanViewModel kanban = KanbanViewModel.Build(
            [
                new KanbanProjectSource(TheseusProject, "Theseus", _views.Theseus(SessionLifecycle.Running)) { WaitingCount = 2 },
                new KanbanProjectSource(ProjectViewFixtures.BuildYourMarket, "BuildYourMarket MCP", _views.BuildYourMarket()),
            ],
            _views.Settings, _ => null, _ => { }, (_, _) => { });
        KanbanView view = new KanbanView { DataContext = kanban, Width = width, Height = height };

        Lay(view);

        return (view, kanban);
    }

    private static T Named<T>(DependencyObject root, string name) where T : FrameworkElement =>
        Descendants<T>(root).Single(element => element.Name == name);

    private static IEnumerable<Border> DrawnCards(DependencyObject root) => Descendants<Border>(root).Where(border => border.Name == "CardFrame");

    private static void Lay(FrameworkElement view)
    {
        view.Measure(new Size(view.Width, view.Height));
        view.Arrange(new Rect(0, 0, view.Width, view.Height));
        view.UpdateLayout();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T each in Descendants<T>(child))
            {
                yield return each;
            }
        }
    }
}
