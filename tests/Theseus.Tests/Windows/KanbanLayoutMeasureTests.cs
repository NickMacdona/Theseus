using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Theseus.App.ViewModels;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using Theseus.Tests.ViewModels;

namespace Theseus.Tests.Windows;

/// <summary>
/// All projects laid out in the real main window, with the app's resources, over a real projects folder (projects-kanban
/// spec AC 26): opened, then redrawn in place as a refresh does. It runs only when <c>THESEUS_KANBAN_MEASURE</c> names a
/// folder, so no machine path lives in the repo; the projects are only read.
/// </summary>
[TestFixture]
[Explicit("Measures a real projects folder named by THESEUS_KANBAN_MEASURE")]
public class KanbanLayoutMeasureTests
{
    [Test]
    public void AllProjects_OnARealProjectsFolder_OpensAndRedrawsInTime()
    {
        var folder = Environment.GetEnvironmentVariable("THESEUS_KANBAN_MEASURE");

        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            Assert.Ignore("Set THESEUS_KANBAN_MEASURE to a projects folder.");
        }

        MainWindowFixture.Run((window, shell) =>
        {
            var settings = new MemorySettingsStore();
            var actions = new ProjectViewActions(_ => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { });
            var readings = ProjectCatalog.Read(folder).Where(reading => reading.IsReadable).ToList();
            var content = (FrameworkElement)window.Content;
            var times = new List<double>();
            KanbanViewModel Build() => KanbanViewModel.Build(
                [.. readings.Select(reading => new KanbanProjectSource(reading.Name, reading.File!.Title,
                    ProjectViewModel.Build(reading, PiecesOfWork.Build(reading, _ => null, [], []), new LinkStatus([], []), [], settings, actions)))],
                settings, _ => null, _ => { }, (_, _) => { });

            var shown = Build();

            for (var round = 0; round < 4; round++)
            {
                var whole = round is 0 or 3;
                var next = round == 0 ? shown : Build();
                var watch = Stopwatch.StartNew();

                if (whole)
                {
                    // The fourth is opened again, warm: the first open in a run also pays for loading the templates once.
                    shown = next;
                    shell.ShowAllProjects(shown, [new ProjectTabViewModel(readings[0].Name, readings[0].Name, false, null)]);
                }
                else
                {
                    Assert.That(shown.TryAdopt(next), Is.True);
                }

                content.Measure(new Size(1400, 760));
                content.Arrange(new Rect(0, 0, 1400, 760));
                content.UpdateLayout();
                times.Add(watch.Elapsed.TotalMilliseconds);
                TestContext.Out.WriteLine($"{(round == 0 ? "opened" : whole ? "opened again" : "redrawn")}: {shown.Rows.Count} rows, {shown.Cards.Count()} cards "
                    + $"({shown.Cards.Count(card => card.IsRealised)} drawn in full), laid out in {watch.Elapsed.TotalMilliseconds:F0} ms, {Count(content)} elements");
            }

            // The first open in a process also loads the templates once; the measure is the redraws and an open after.
            Assert.That(times.Skip(1).Max(), Is.LessThan(300));
        });
    }

    private static int Count(DependencyObject root)
    {
        var count = 1;

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            count += Count(VisualTreeHelper.GetChild(root, index));
        }

        return count;
    }
}
