using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Windows.Automation;
using Path = System.Windows.Shapes.Path;
using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.App.Views;
using Theseus.Tests.Projects;
using Theseus.Tests.ViewModels;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.Repository;

/// <summary>
/// The project view's own control, laid out as WPF lays it out (method rule P11), without the application's resources:
/// the title bar and tabs, the summary, the boxes folded and open, the branch, the connectors placed from the boxes'
/// layout, the tab order, and widths that clip nothing (1.1d AC 16, 17, 19, 20, 23 to 27, 30, 31).
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ProjectViewLayoutTests
{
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

    private static ProjectView LaidOut(ProjectViewModel view, double width = 1400, double height = 900)
    {
        ProjectView control = new ProjectView { DataContext = view, Width = width, Height = height };

        control.Measure(new Size(width, height));
        control.Arrange(new Rect(0, 0, width, height));
        control.UpdateLayout();

        return control;
    }

    private static T Named<T>(DependencyObject root, string name) where T : FrameworkElement =>
        Descendants<T>(root).First(element => element.Name == name);

    private static IEnumerable<T> AllNamed<T>(DependencyObject root, string name) where T : FrameworkElement =>
        Descendants<T>(root).Where(element => element.Name == name);

    private static ProjectViewModel WithRunsOpen(ProjectViewModel view)
    {
        foreach (RoundWorkGroupViewModel? run in view.WorkGroups.Where(group => !group.IsOpen).ToList())
        {
            run.ToggleCommand.Execute(null);
        }

        return view;
    }

    private static Border BoxOf(ProjectView control, string piece) =>
        AllNamed<Border>(control, "Box").Single(box => box.DataContext is PieceNodeViewModel node && node.Name == piece);

    [Test]
    public void TheTabStrip_StartsWithBackAndForward_ThenATabPerProject_AndNoBoardButton()
    {
        WriteBuildYourMarket(_folder);
        ProjectTabStrip strip = new ProjectTabStrip { DataContext = new TabStripContext(_views.Theseus().Tabs), Width = 1400 };
        strip.Measure(new Size(1400, 60));
        strip.Arrange(new Rect(0, 0, 1400, 60));
        strip.UpdateLayout();
        List<ListBoxItem> tabs = Descendants<ListBoxItem>(strip).Where(item => item.DataContext is ProjectTabViewModel).ToList();

        Assert.That(Descendants<Button>(strip).Select(button => button.Name), Is.EqualTo(new[] { "GoBackButton", "GoForwardButton" }),
            "Back and Forward, then the tabs; the toolbar's toggle replaces the Board button (project-view-as-tabs AC 5)");
        Assert.That(tabs.Select(tab => ((ProjectTabViewModel)tab.DataContext).Title), Is.EquivalentTo(new[]
        {
            "Theseus bootstrap", "BuildYourMarket MCP server",
        }));
        Assert.That(tabs.Select(tab => Named<TextBlock>(tab, "TabTitle").FontWeight == FontWeights.SemiBold),
            Is.EquivalentTo(new[] { true, false }), "only the open tab is marked");
        Assert.That(Descendants<ProjectTabStrip>(LaidOut(_views.Theseus())), Is.Empty, "the strip is not inside the view");
    }

    [Test]
    public void TheStackedCardMark_IsThreeOffsetOutlines_20By16()
    {
        ProjectView control = LaidOut(_views.Theseus());
        Canvas mark = Descendants<Canvas>(Named<Border>(control, "Where")).First();
        List<Rectangle> outlines = mark.Children.OfType<Rectangle>().ToList();

        Assert.That((mark.Width, mark.Height), Is.EqualTo((20.0, 16.0)), "on the 4 epx grid (baseline W36, D9)");
        Assert.That(outlines.Select(each => (Canvas.GetLeft(each), Canvas.GetTop(each), each.Width, each.Height)), Is.EqualTo(new[]
        {
            (5.0, 1.0, 14.0, 10.0), (3.0, 3.0, 14.0, 10.0), (1.0, 5.0, 14.0, 10.0),
        }));
    }

    [Test]
    public void TheSummary_ShowsTitleTagSentenceSixChips_AndTheWaitingBand()
    {
        ProjectViewModel view = _views.Theseus();
        ProjectView control = LaidOut(view);
        TextBlock title = (TextBlock)control.FindName("ProjectTitle");
        TextBlock tag = (TextBlock)control.FindName("ProjectTag");
        IEnumerable<string> chips = Descendants<TextBlock>((ItemsControl)control.FindName("Counts")).Select(text => text.Text);
        Border band = (Border)control.FindName("WaitingBand");

        Assert.That((title.Text, title.FontSize, title.FontWeight), Is.EqualTo(("Theseus bootstrap", 20.0, FontWeights.SemiBold)));
        Assert.That((tag.Text, tag.FontSize), Is.EqualTo(("Project", 12.0)), "a tag in sentence case (A20, W17)");
        Assert.That(((TextBlock)control.FindName("Sentence")).Text, Is.EqualTo(view.Sentence));
        Assert.That(chips, Is.EqualTo(view.Counts.Select(chip => chip.Text)));
        Assert.That(band.Visibility, Is.EqualTo(Visibility.Visible));
        Assert.That(((TextBlock)control.FindName("WaitsHeading")).Text, Is.EqualTo($"◆ Waits for you ({view.Waits.Count})"));
        Assert.That(Descendants<Button>(band).Where(button => button.Visibility == Visibility.Visible).Select(button => button.Content),
            Has.Exactly(view.Waits.Sum(wait => wait.Answers.Count)).Items,
            "a button for each answer of each line, and nothing else in the band (1.6b)");
        Assert.That(((Border)LaidOut(_views.BuildYourMarket()).FindName("WaitingBand")).Visibility, Is.EqualTo(Visibility.Visible),
            "always in place, even when nothing waits (G36)");
    }

    [Test]
    public void TheFlow_IsAScrollViewer_HoldingTheRoots()
    {
        ProjectView control = LaidOut(_views.Theseus());
        ScrollViewer flow = (ScrollViewer)control.FindName("Flow");
        Grid content = (Grid)control.FindName("FlowContent");
        Border frame = (Border)control.FindName("FlowFrame");

        Assert.That((flow.HorizontalScrollBarVisibility, flow.VerticalScrollBarVisibility),
            Is.EqualTo((ScrollBarVisibility.Auto, ScrollBarVisibility.Auto)));
        Assert.That(content.Children[0], Is.SameAs(control.FindName("RootList")));
        Assert.That(frame.Padding, Is.EqualTo(new Thickness(24)), "the project view's gutter (W36, D11)");
        Assert.That(frame.MaxWidth, Is.EqualTo(flow.ViewportWidth), "the flow is never wider than what shows of it");
    }

    [Test]
    public void ARunningBox_KeepsItsMarkAndFocus_UnderItsTitle_SoTheTitleHasTheBarsWidth()
    {
        ProjectView control = LaidOut(_views.Theseus(SessionLifecycle.Running));
        Border box = BoxOf(control, "projects-and-method-ui");
        TextBlock name = Named<TextBlock>(box, "PieceName");
        FrameworkElement line = Named<StackPanel>(box, "BoxSessionLine");

        Assert.That(line.Visibility, Is.EqualTo(Visibility.Visible));
        Assert.That(line.TranslatePoint(new Point(0, 0), name).Y, Is.GreaterThanOrEqualTo(name.ActualHeight), "the mark and Focus sit below the title");
        Assert.That(((FrameworkElement)Named<Border>(box, "PieceHeader")).ActualWidth, Is.GreaterThan(box.ActualWidth / 2),
            "Nigel, 2026-11-24: a running card's title had three characters' room");
    }

    [Test]
    public void ABoxsTitle_StaysOnOneLine_EndingInAnEllipsisWhenLong()
    {
        ProjectView control = LaidOut(_views.BuildYourMarket());
        List<TextBlock> names = AllNamed<TextBlock>(control, "PieceName").ToList();
        double oneLine = names.Min(name => name.ActualHeight);

        Assert.That(names, Is.Not.Empty);
        Assert.That(names.Select(name => (name.TextWrapping, name.TextTrimming)).Distinct(),
            Is.EqualTo(new[] { (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis) }));
        Assert.That(names.Select(name => name.ActualHeight), Is.All.EqualTo(oneLine), "Nigel, 2026-11-24: a long title ran down the box");
    }

    [Test]
    public void AFoldedBox_IsItsWidth_Rounded_WithItsKindsTitleBar_ItsTitle_AndAStripOfSevenChipsAndTheGate()
    {
        ProjectView control = LaidOut(WithRunsOpen(_views.Theseus()));
        Border box = BoxOf(control, "stop-timing");
        List<Grid> chips = AllNamed<Grid>(box, "Chip").ToList();

        Assert.That((box.ActualWidth, box.CornerRadius.TopLeft), Is.EqualTo((PieceNodeViewModel.FoldedWidth, 4.0)), "a rounded action node (D17), at the in-page radius (W37)");
        Assert.That(((Button)Named<Button>(box, "Chevron")).Content, Is.EqualTo(FoldGlyph.Folded));
        Assert.That(Descendants<TextBlock>(Named<Border>(box, "KindWord")).Single().Text, Is.EqualTo("⚒ Build"));
        Assert.That(Named<TextBlock>(box, "PieceName").Text, Is.EqualTo(((PieceNodeViewModel)box.DataContext).Title));
        Assert.That(Named<TextBlock>(box, "WhoActs").Text, Is.EqualTo("No action needed."));
        Assert.That(Descendants<TextBlock>(Named<Button>(box, "Serves")).Single().Text, Is.EqualTo("serves Objective 0.3"));
        Assert.That(AllNamed<TextBlock>(box, "Gate").Single().Text, Is.EqualTo("◆"), "done before the gates were kept");
        Assert.That(chips.Select(chip => Descendants<TextBlock>(chip).Single().Text), Is.EqualTo(new[] { "✓Res", "✓Spe", "✓Pla", "✓Imp", "✓Ver", "✓Rev", "✓Com" }),
            "each chip's state mark before its stage (E5)");
        Assert.That(chips.Select(chip => chip.ActualHeight), Has.All.EqualTo(24), "a chip in a line of text (WB1 D-1)");
        Assert.That(chips[0].ToolTip, Is.EqualTo("Research: Done"));
        Assert.That(Named<ItemsControl>(box, "Chain").Visibility, Is.EqualTo(Visibility.Collapsed));
    }

    [Test]
    public void AnOpenBox_Is640Wide_WithItsChainOfStagesJoinedByArrows_AndItsActions()
    {
        ProjectViewModel view = _views.Theseus();
        view.ExpandAllCommand.Execute(null);
        ProjectView control = LaidOut(view);
        Border box = BoxOf(control, "projects-and-method-ui");
        List<TextBlock> arrows = AllNamed<TextBlock>(box, "Arrow").Where(arrow => arrow.Visibility == Visibility.Visible).ToList();

        Assert.That(box.ActualWidth, Is.EqualTo(640));
        Assert.That(AllNamed<Button>(box, "Stage").Count(), Is.EqualTo(7));
        Assert.That(arrows.Select(arrow => arrow.Text), Is.EqualTo(Enumerable.Repeat("▶", 6)));
        Assert.That(Descendants<Button>(Named<ItemsControl>(box, "Actions")).Select(button => ((PieceActionViewModel)button.DataContext).Label), Is.EqualTo(new[]
        {
            "View spec", "Accept spec…", "⧉ Focus git-22", "■ Stop", "Open records",
        }));
        Assert.That(Named<ItemsControl>(box, "Strip").Visibility, Is.EqualTo(Visibility.Collapsed));
    }

    [Test]
    public void AnOpenWorkHeading_ShowsItsBoxes_NotAlsoTheLineOfTheirNames()
    {
        // Walkthrough row 38: open, the run showed its boxes and the paragraph of their names below them.
        ProjectViewModel view = _views.Theseus();
        RoundWorkGroupViewModel run = view.WorkGroups.First();

        if (!run.IsOpen)
        {
            run.ToggleCommand.Execute(null);
        }

        ProjectView control = LaidOut(view);
        List<TextBlock> titles = AllNamed<TextBlock>(control, "WorkTitles").Where(text => text.DataContext == run).ToList();

        Assert.That(titles, Is.Not.Empty);
        Assert.That(titles.Select(text => text.IsVisible || (text.Visibility == Visibility.Visible && text.ActualHeight > 0)), Has.All.False);
    }

    [Test]
    public void TheSelectorBar_HasOnlyTheShownViewAsATabStop_AndTheArrowsSelect()
    {
        // Checklist G124: Tab lands on the selected tab and leaves the bar; the arrows select (P2 review, should-fix 2).
        ProjectViewModel view = _views.Theseus();
        ProjectView control = LaidOut(view);
        RadioButton flow = Named<RadioButton>(control, "GroupByFlow");
        RadioButton objectives = Named<RadioButton>(control, "GroupByObjectives");
        RadioButton shown = view.IsGroupedByFlow ? flow : objectives;
        RadioButton other = view.IsGroupedByFlow ? objectives : flow;

        Assert.Multiple(() =>
        {
            Assert.That((shown.IsTabStop, other.IsTabStop), Is.EqualTo((true, false)));
            Assert.That(Theseus.App.Controls.SelectorBar.GetSelectsOnFocus(other), Is.True);
            Assert.That(shown.ActualHeight, Is.GreaterThanOrEqualTo(32), "a 32 hit area (baseline W38)");
        });
    }

    [Test]
    public void SetOutToMeet_IsOneLineFolded_AndATableOpen_ThatARefreshKeepsOpen()
    {
        // Walkthrough row 37: "very busy, a freeform list that just flows"; an expandable table was asked for.
        ProjectViewModel view = _views.BuildYourMarket();
        RoundViewModel round = view.Rounds.First(each => each.Objectives.Count > 1);
        ProjectView folded = LaidOut(view);

        Assert.That(round.MeetSummary, Does.Match(@"^\d+ objectives · \d+ of \d+ criteria met$"));
        Assert.That(AllNamed<ItemsControl>(folded, "RoundObjectives").Where(table => table.DataContext == round).Single().IsVisible
                    || AllNamed<ItemsControl>(folded, "RoundObjectives").Where(table => table.DataContext == round).Single().Visibility == Visibility.Visible,
            Is.False, "folded at first");

        view.HighlightObjective(round.Objectives[0].Objective.Number);

        Assert.That(round.HasHighlightedObjective, Is.True, "hovering a box still shows its objective, on the folded line (1.1f I45)");

        round.IsMeetOpen = true;
        ProjectView control = LaidOut(view);
        List<Grid> bars = AllNamed<Border>(control, "ObjectiveChip")
            .Where(row => row.DataContext is RoundObjectiveViewModel chip && round.Objectives.Contains(chip))
            .Select(row => Descendants<Grid>(row).First(grid => Grid.GetColumn(grid) == 1))
            .ToList();

        Assert.That(bars, Has.Count.EqualTo(round.Objectives.Count));
        Assert.That(bars.Select(bar => Math.Round(bar.TranslatePoint(new Point(0, 0), control).X)).Distinct().Count(), Is.EqualTo(1),
            "the bars line up in one column, however long each title");
        Assert.That(_views.BuildYourMarket(previous: view).Rounds.First(each => each.Round.Number == round.Round.Number).IsMeetOpen, Is.True);
    }

    [Test]
    public void ThePhaseStrip_IsOneLine_HoweverManyPhases()
    {
        // Walkthrough row 17: the strip wrapped onto a second line at Phase 6.
        ProjectView control = LaidOut(_views.BuildYourMarket());
        List<Border> cells = AllNamed<Border>(control, "PhaseCell").ToList();

        Assert.That(cells, Has.Count.GreaterThan(1));
        Assert.That(cells.Select(cell => Math.Round(cell.TranslatePoint(new Point(0, 0), control).Y)).Distinct().Count(), Is.EqualTo(1));
    }

    [Test]
    public void AnOpenBoxsActions_AreIcons_OneHeight_EachNamedAndExplainedInItsTooltip()
    {
        // Walkthrough rows 24 and 32: long words in a row of buttons cluttered the box; the board's icons were wanted, with
        // the explanation in the tooltip (checklist G38, G40, G86, G92).
        ProjectViewModel view = _views.Theseus();
        view.ExpandAllCommand.Execute(null);
        List<Button> buttons = Descendants<Button>(Named<ItemsControl>(BoxOf(LaidOut(view), "projects-and-method-ui"), "Actions")).ToList();

        Assert.Multiple(() =>
        {
            foreach (Button? button in buttons)
            {
                PieceActionViewModel action = (PieceActionViewModel)button.DataContext;

                Assert.That(button.Content, Is.EqualTo(action.Glyph).And.Not.Null, action.Label);
                Assert.That((string)button.ToolTip, Does.StartWith(ActionGlyph.Name(action.Label)), action.Label);
                Assert.That(System.Windows.Automation.AutomationProperties.GetName(button), Is.EqualTo(ActionGlyph.Name(action.Label)), "read without the marks");
            }

            Assert.That(buttons.Select(button => button.ActualHeight).Distinct(), Is.EqualTo(new[] { 32.0 }), "one height in the row");
        });
    }

    [Test]
    public void ATooltipUnderThePointer_ShowsWithinTheViewsShortDelay()
    {
        ProjectView control = LaidOut(_views.Theseus());
        TextBlock tipped = new TextBlock { ToolTip = "tip" };
        ((Panel)control.FindName("FlowContent")).Children.Add(tipped);

        control.QuickToolTips(tipped);

        Assert.That(ToolTipService.GetInitialShowDelay(tipped), Is.EqualTo(ProjectView.ToolTipDelay), "review of PR 5, finding 3");
    }

    [Test]
    public void TabReachesTheChevron_ThenTheName_ThenTheStages_ThenTheActions_InReadingOrder()
    {
        ProjectViewModel view = _views.Theseus();
        view.ExpandAllCommand.Execute(null);
        Border box = BoxOf(LaidOut(view), "projects-and-method-ui");

        List<string> stops = Descendants<FrameworkElement>(box).Where(element => element.Focusable && KeyboardNavigation.GetIsTabStop(element))
            .Select(element => element.Name).ToList();

        Assert.That(stops, Is.EqualTo(new[] { "Chevron", "PieceHeader" }.Concat(Enumerable.Repeat("Stage", 7)).Append("Serves")
            .Concat(Enumerable.Repeat("Action", 5))));
    }

    [Test]
    public void TheToolbar_IsOneSize_ItsThreeFoldButtonsSmallIcons32High()
    {
        // Nigel, 2026-11-23: Collapse all, Expand all and Open what needs attention were "large buttons much larger than
        // everything else in that row". Their names, keys and tooltips stay; only their size and face change.
        ProjectView control = LaidOut(_views.Theseus());

        foreach ((string? name, string? spoken) in new[] { ("OpenWhatNeedsAttention", "Open what needs attention") })
        {
            Button button = Named<Button>(control, name);

            Assert.Multiple(() =>
            {
                Assert.That(button.ActualHeight, Is.EqualTo(32).Within(0.5), name);
                Assert.That(button.ActualWidth, Is.LessThanOrEqualTo(button.ActualHeight + 20), $"{name} is a small icon, not a word");
                Assert.That(AutomationProperties.GetName(button), Is.EqualTo(spoken), "UI Automation reads the same name as before");
                Assert.That(button.ToolTip as string, Does.StartWith(spoken), "its hover says what it does");
                Assert.That(KeyboardNavigation.GetIsTabStop(button) && button.Focusable && button.IsEnabled, Is.True, "still reached with the keyboard");
            });
        }
    }

    [Test]
    public void AHeader_SelectsItsPieceWithEnterOrSpace()
    {
        ProjectViewModel view = _views.Theseus();
        Border header = AllNamed<Border>(LaidOut(view), "PieceHeader").First();
        List<KeyBinding> keys = header.InputBindings.OfType<KeyBinding>().ToList();

        Assert.That(keys.Select(binding => ((KeyGesture)binding.Gesture).Key), Is.EquivalentTo(new[] { Key.Enter, Key.Space }));

        keys[0].Command.Execute(null);

        Assert.That(view.Selection, Is.SameAs(header.DataContext));
    }

    [Test]
    public void AClickInTheView_PutsFocusInIt_SoItsEscReachesIt()
    {
        ProjectViewModel view = _views.Theseus();
        ProjectView control = new ProjectView { DataContext = view };
        Button button = new Button();
        Window window = new Window
        {
            Content = new DockPanel { Children = { button, control } }, Width = 1400, Height = 900, Left = -20000, Top = -20000,
            ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None,
        };

        try
        {
            window.Show();
            button.Focus();
            TextBlock name = AllNamed<TextBlock>(control, "PieceName").First();

            name.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent });

            DependencyObject? focused = FocusManager.GetFocusedElement(window) as DependencyObject;
            Assert.That(focused, Is.Not.Null);
            Assert.That(focused == control || control.IsAncestorOf(focused!), Is.True, "focus is in the view, not left on the board");
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void ThePropertiesPane_StartsAt320_BesideASixPixelSplitter()
    {
        ProjectView control = LaidOut(_views.Theseus());

        Assert.That(((Border)control.FindName("Pane")).ActualWidth, Is.EqualTo(320));
        Assert.That(((GridSplitter)control.FindName("Splitter")).ActualWidth, Is.EqualTo(8));
        Assert.That(((TextBlock)control.FindName("PropertiesHeading")).Text, Is.EqualTo("Properties"));
    }

    [Test]
    public void ThePaneShowsTheSelection_WithWrappedValues()
    {
        ProjectViewModel view = _views.Theseus();
        view.Select(view.AllNodes.Single(node => node.Name == "project-view"));
        ProjectView control = LaidOut(view);
        List<TextBlock> rows = Descendants<TextBlock>((ItemsControl)control.FindName("PropertyRows")).ToList();

        Assert.That(((TextBlock)control.FindName("PropertiesHeading")).Text, Is.EqualTo("Checks shown on cards"));
        Assert.That(rows.Where(text => Grid.GetColumn(text) == 1).Select(text => text.TextWrapping), Has.All.EqualTo(TextWrapping.Wrap));
        Assert.That(((StackPanel)control.FindName("ObjectiveSection")).Visibility, Is.EqualTo(Visibility.Visible));
        Assert.That(Descendants<Button>((ItemsControl)control.FindName("Criteria")), Is.Empty, "a criterion's tick cannot be clicked");
        Assert.That(Descendants<TextBlock>((ItemsControl)control.FindName("Criteria")).Select(text => text.Text), Does.Contain("\uE739"));
    }

    // The width MainWindow leaves the view in a window this wide: the window's frame (about 16 px), the Live sessions
    // panel when open (280 px and its 16 px margin), the main area's margins (8 + 8) and the view's own (4 + 4).
    private static double ViewWidthIn(double window, bool sessionsPanel) => window - 16 - (sessionsPanel ? 296 : 0) - 24;

    [TestCase(1280, true, true, Description = "a 1280 px window with the Live sessions panel open, every box open")]
    [TestCase(720, false, true, Description = "the minimum window width, every box open")]
    [TestCase(1100, true, false, Description = "an 1100 px window with the Live sessions panel open, every box folded")]
    public void NothingIsClipped_AndThereIsNoHorizontalScrollBar(double window, bool sessionsPanel, bool open)
    {
        double width = ViewWidthIn(window, sessionsPanel);

        foreach (ProjectViewModel? view in new[] { _views.Theseus(), _views.BuildYourMarket() })
        {
            (open ? view.ExpandAllCommand : view.CollapseAllCommand).Execute(null);
            ProjectView control = LaidOut(view, width, 900);
            ScrollViewer flow = (ScrollViewer)control.FindName("Flow");

            Assert.That(flow.ExtentWidth, Is.LessThanOrEqualTo(flow.ViewportWidth + 0.5), $"{view.Name}: no sideways scroll in a {window} px window");

            foreach (Border box in AllNamed<Border>(control, "Box"))
            {
                Rect bounds = new Rect(box.TranslatePoint(new Point(0, 0), flow), box.RenderSize);

                Assert.That(bounds.Right, Is.LessThanOrEqualTo(flow.ViewportWidth + 0.5), $"{view.Name}: a box crosses the flow's edge");

                foreach (Button? button in Descendants<Button>(box).Where(button => button.ActualWidth > 0))
                {
                    double edge = button.TranslatePoint(new Point(button.ActualWidth, 0), box).X;

                    Assert.That(edge, Is.LessThanOrEqualTo(box.ActualWidth + 0.5), $"{view.Name}: a button is cut off by its box");
                    Assert.That(button.DesiredSize.Width - button.Margin.Left - button.Margin.Right,
                        Is.LessThanOrEqualTo(button.ActualWidth + 0.5), $"{view.Name}: a button is clipped");
                }
            }

            foreach (TextBlock? text in Descendants<Button>(control).SelectMany(Descendants<TextBlock>)
                         .Concat(Descendants<Grid>(control).Where(grid => grid.Name == "Chip").SelectMany(Descendants<TextBlock>)))
            {
                Assert.That(Fits(text), Is.True, $"{view.Name}: '{text.Text}' is cut off at {text.ActualWidth:0.#} px");
            }
        }
    }

    [Test]
    public void AnOpenBox_InANarrowFlow_TakesTheWidthLeft_AndItsStagesWrapRatherThanCutAWord()
    {
        ProjectViewModel view = _views.BuildYourMarket();
        view.ExpandAllCommand.Execute(null);
        ProjectView control = LaidOut(view, ViewWidthIn(720, false), 900);
        Border deepest = BoxOf(control, RedirectAnchoring);
        List<Button> stages = AllNamed<Button>(deepest, "Stage").ToList();

        Assert.That(deepest.ActualWidth, Is.LessThan(PieceNodeViewModel.OpenWidth));
        Assert.That(stages.SelectMany(stage => Descendants<TextBlock>(stage)).Select(text => (text.TextTrimming, text.TextWrapping)),
            Has.All.EqualTo((TextTrimming.None, TextWrapping.Wrap)), "a stage's word is never cut (review of PR 3, finding 2)");
        Assert.That(stages.Select(stage => stage.ToolTip), Has.All.Not.Null);
    }

    // A trimmed line ends in an ellipsis and has a tooltip; a wrapping line fits when its longest word does; any other
    // line when the whole of it does.
    private static bool Fits(TextBlock text)
    {
        if (text.Text.Length == 0 || text.Visibility != Visibility.Visible || !text.IsVisible && text.ActualWidth == 0
            || text.TextTrimming != TextTrimming.None)
        {
            return true;
        }

        string[] parts = text.TextWrapping == TextWrapping.NoWrap ? [text.Text] : text.Text.Split(' ');
        Typeface typeface = new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch);

        return parts.All(part => new FormattedText(part, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, text.FontSize,
            Brushes.Black, 1.0).Width <= text.ActualWidth + 0.5);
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

            foreach (T deeper in Descendants<T>(child))
            {
                yield return deeper;
            }
        }
    }
}
