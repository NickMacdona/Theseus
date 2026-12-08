using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Theseus.App.Controls;
using Theseus.App.ViewModels;
using Theseus.App.Views;
using Theseus.Tests.Projects;
using Theseus.Tests.ViewModels;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.Windows;

/// <summary>
/// The kanban in the main window's All projects tab (projects-kanban spec AC 1): with the tab open, the pane draws the
/// shell's kanban through the app's own template, and the project tabs, which move between projects, are hidden.
/// </summary>
[TestFixture]
public class AllProjectsTabTests
{
    [Test]
    public void WithAllProjectsOpen_TheMainAreaDrawsTheKanban_AndTheProjectTabsAreHidden()
    {
        using TestProjectsFolder folder = TestProjectsFolder.Create();
        ProjectViews views = new ProjectViews(folder);

        MainWindowFixture.Run((window, shell) =>
        {
            KanbanViewModel kanban = KanbanViewModel.Build(
                [
                    new KanbanProjectSource(TheseusProject, "Theseus", views.Theseus()) { WaitingCount = 2 },
                    new KanbanProjectSource(BuildYourMarket, "BuildYourMarket MCP", views.BuildYourMarket()),
                ],
                views.Settings, _ => null, _ => { }, (_, _) => { });

            shell.ShowAllProjects(kanban, [new ProjectTabViewModel(TheseusProject, "Theseus", false, null)]);
            FrameworkElement content = (FrameworkElement)window.Content;
            content.Measure(new Size(1400, 760));
            content.Arrange(new Rect(0, 0, 1400, 760));
            content.UpdateLayout();

            ContentControl pane = (ContentControl)window.FindName("AllProjectsPane");
            KanbanView? drawn = Descendants<KanbanView>(pane).SingleOrDefault();

            Assert.Multiple(() =>
            {
                Assert.That(pane.Visibility, Is.EqualTo(Visibility.Visible));
                Assert.That(drawn?.DataContext, Is.SameAs(kanban), "the app's template draws the shell's kanban");
                Assert.That(drawn?.ActualWidth, Is.GreaterThan(0));
                Assert.That(((FrameworkElement)window.FindName("ProjectTabStrip")).Visibility, Is.EqualTo(Visibility.Collapsed), "the tabs move between projects");
            });

            if (Environment.GetEnvironmentVariable("THESEUS_KANBAN_SCREENSHOT") is { Length: > 0 } path)
            {
                Save(content, path);
            }
        });
    }

    // A collapsed column is its icon alone, in the icon font and its own colour (Nigel, 2026-11-28: its rotated name was
    // too small to read); open, the same icon heads it beside its name.
    [Test]
    public void ACollapsedColumn_ShowsItsIconInTheIconFontAndItsColour_WithItsCount_ThenItsName()
    {
        using TestProjectsFolder folder = TestProjectsFolder.Create();
        ProjectViews views = new ProjectViews(folder);

        MainWindowFixture.Run((window, shell) =>
        {
            KanbanViewModel kanban = KanbanViewModel.Build(
                [new KanbanProjectSource(TheseusProject, "Theseus", views.Theseus()) { WaitingCount = 2 }],
                views.Settings, _ => null, _ => { }, (_, _) => { });
            KanbanColumnViewModel plan = kanban.Columns.Single(column => column.Name == "Plan");
            plan.ToggleCommand.Execute(null);

            shell.ShowAllProjects(kanban, [new ProjectTabViewModel(TheseusProject, "Theseus", false, null)]);
            FrameworkElement content = (FrameworkElement)window.Content;
            content.Measure(new Size(1400, 760));
            content.Arrange(new Rect(0, 0, 1400, 760));
            content.UpdateLayout();

            KanbanView drawn = Descendants<KanbanView>((ContentControl)window.FindName("AllProjectsPane")).Single();
            Button strip = Descendants<Button>(drawn).Single(button => button.Name == "CollapsedIcon" && button.DataContext == plan);
            List<TextBlock> words = Descendants<TextBlock>(strip).ToList();
            KanbanColumnViewModel research = kanban.Columns.Single(column => column.Name == "Research");
            GlyphText heading = Descendants<GlyphText>(drawn).Single(glyph => glyph.Name == "HeaderIcon" && glyph.DataContext == research);

            Assert.Multiple(() =>
            {
                Assert.That(plan.IsCollapsed, Is.True);
                Assert.That(words.Select(block => block.Text), Is.EqualTo(new[] { plan.Glyph, plan.CountText, plan.Name }), "icon and count, then name");
                Assert.That(words[0].FontFamily.Source, Does.Contain("Icons").Or.Contain("MDL2"));
                Assert.That(words[0].Foreground, Is.SameAs(drawn.FindResource("StagePlanBrush")));
                Assert.That(heading.Text, Is.EqualTo(research.Glyph));
                Assert.That(heading.Foreground, Is.SameAs(drawn.FindResource("StageResearchBrush")));
                Assert.That(strip.ToolTip, Is.EqualTo(plan.CollapsedToolTip));
            });

            if (Environment.GetEnvironmentVariable("THESEUS_COLLAPSED_SCREENSHOT") is { Length: > 0 } path)
            {
                Save(content, path);
            }
        });
    }

    private static void Save(FrameworkElement content, string path)
    {
        RenderTargetBitmap bitmap = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        PngBitmapEncoder png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));

        using FileStream file = File.Create(path);
        png.Save(file);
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
