using System.Windows;
using System.Windows.Controls;
using Theseus.App;
using Theseus.App.Controls.Selection;
using Theseus.App.ViewModels;
using Theseus.App.Views;
using Theseus.Tests.Projects;
using Theseus.Tests.ViewModels;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.Selection;

/// <summary>
/// Each pane of the project page selected whole with Select all and copied: the text is what the pane shows, in reading
/// order, with each criterion's box as [x] or [ ] and no words from its command buttons.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class ProjectPaneCopyTests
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

    [Test]
    public void TheObjectivesView_CopiesEveryShownObjectiveAndCriterion_InReadingOrder()
    {
        ProjectViewModel view = _views.Theseus();
        view.IsGroupedByObjectives = true;
        OpenEverything(view);

        string copied = CopyAll(view, "FlowFrame");
        List<string> expected = [];

        foreach (PhaseHeadingViewModel phase in view.Phases)
        {
            foreach (ObjectiveHeadingViewModel objective in phase.Objectives)
            {
                expected.Add(objective.Heading);
                expected.AddRange(objective.Criteria.Select(criterion => $"{(criterion.IsTicked ? "[x]" : "[ ]")}  {criterion.Text}"));
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(expected, Has.Some.StartsWith("[ ]  "), "the fixture has an unticked criterion");
            Assert.That(InOrder(copied, expected), Is.True, copied);
            Assert.That(copied, Does.Not.Contain("Rename objective"), "a command button's words are not copied");
            Assert.That(copied.Any(character => character is >= '\uE000' and <= '\uF8FF'), Is.False, "icons are left out");
        });
    }

    [Test]
    public void TheRoundsView_CopiesItsRoundsTitles()
    {
        ProjectViewModel view = _views.Theseus();

        string copied = CopyAll(view, "FlowFrame");

        Assert.That(InOrder(copied, [.. view.Rounds.Select(round => round.Title)]), Is.True, copied);
    }

    [Test]
    public void TheDetailsPane_CopiesItsHeading_EachRowAsLabelAndValue_AndItsCriteria()
    {
        ProjectViewModel view = _views.Theseus();
        view.Select(view.AllNodes.First(node => node.Piece.ObjectiveNumber is not null));
        PropertiesViewModel properties = view.Properties;

        string copied = CopyAll(view, "Properties");
        List<string> expected = [properties.Heading, .. properties.Rows.Select(row => $"{row.Label}  {row.Value}")];
        expected.AddRange(properties.Criteria.Select(criterion => $"{(criterion.IsTicked ? "[x]" : "[ ]")}  {criterion.Text}"));

        Assert.Multiple(() =>
        {
            Assert.That(properties.Rows, Is.Not.Empty);
            Assert.That(InOrder(copied, expected), Is.True, copied);
        });
    }

    [Test]
    public void TheHeader_CopiesTheTitleAndTheSentence()
    {
        ProjectViewModel view = _views.Theseus();

        string copied = CopyAll(view, "WherePane");

        Assert.That(InOrder(copied, [view.Title, view.Sentence]), Is.True, copied);
    }

    [Test]
    public void TheProjectPropertiesWindow_CopiesItsLabels_ButNotTheTitleBeingEdited()
    {
        ProjectPropertiesWindow window = new(new ProjectPropertiesViewModel("theseus", "Theseus bootstrap", "#5E4BB0", "project.md"))
        {
            Left = -30000, ShowActivated = false, ShowInTaskbar = false,
        };
        window.Show();
        window.UpdateLayout();

        try
        {
            TabItem general = (TabItem)window.FindName("GeneralTab");
            StackPanel pane = (StackPanel)((ScrollViewer)general.Content).Content;
            PaneSelection selection = (PaneSelection)pane.GetValue(PaneSelection.SelectionProperty);
            selection.SelectAll();
            string copied = selection.SelectedText();

            Assert.Multiple(() =>
            {
                Assert.That(copied, Does.StartWith("Title").And.Contain("Colour"));
                Assert.That(copied, Does.Not.Contain("Theseus bootstrap"), "the title is in a box he types in, which keeps its own selection");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [Test]
    public void TheProjectPage_HasNoCopyButtonLeft()
    {
        ProjectViewModel view = _views.Theseus();
        view.IsGroupedByObjectives = true;
        OpenEverything(view);
        Window window = Hosted(view, out ProjectView control);

        try
        {
            Assert.That(PaneSelectionTests.Descendants<Button>(control).Select(button => button.Content as string), Has.None.EqualTo("Copy"));
        }
        finally
        {
            window.Close();
        }
    }

    private static void OpenEverything(ProjectViewModel view)
    {
        foreach (PhaseHeadingViewModel phase in view.Phases)
        {
            phase.IsOpen = true;

            foreach (ObjectiveHeadingViewModel objective in phase.Objectives)
            {
                objective.IsOpen = true;
            }
        }
    }

    private static string CopyAll(ProjectViewModel view, string pane)
    {
        Window window = Hosted(view, out ProjectView control);

        try
        {
            PaneSelection selection = (PaneSelection)((FrameworkElement)control.FindName(pane)).GetValue(PaneSelection.SelectionProperty);
            selection.SelectAll();

            return selection.SelectedText();
        }
        finally
        {
            window.Close();
        }
    }

    private static Window Hosted(ProjectViewModel view, out ProjectView control)
    {
        control = new ProjectView { DataContext = view };
        Window window = new()
        {
            Content = control, Width = 1400, Height = 3000, Left = -30000, Top = 0, ShowActivated = false, ShowInTaskbar = false,
            WindowStyle = WindowStyle.None,
        };
        window.Show();
        window.UpdateLayout();

        return window;
    }

    // Each expected text appears in the copy, on a line after the one before it; a line may hold more, joined on its row.
    private static bool InOrder(string copied, IReadOnlyList<string> expected)
    {
        List<string> lines = [.. copied.Split(Environment.NewLine).Select(line => line.Trim())];
        int at = 0;

        foreach (string line in expected)
        {
            int found = lines.FindIndex(at, each => each.Contains(line.Trim(), StringComparison.Ordinal));

            if (found < 0)
            {
                return false;
            }

            at = found + 1;
        }

        return true;
    }
}
