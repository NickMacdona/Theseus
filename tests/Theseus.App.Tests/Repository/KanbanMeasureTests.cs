using System.Diagnostics;
using Theseus.App.ViewModels;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using Theseus.Tests.ViewModels;
using Theseus.Infrastructure.Persistence.Projects;

namespace Theseus.Tests.Repository;

/// <summary>
/// The kanban built over a real projects folder (projects-kanban spec AC 26): its rows and cards per column, and the time
/// to build it. It runs only when <c>THESEUS_KANBAN_MEASURE</c> names a folder, so no machine path lives in the repo. The
/// projects are read, never written. Layout is timed in the running app, where the theme's resources are loaded; this
/// host lays out the project view itself several times slower than the app does.
/// </summary>
[TestFixture]
[Explicit("Measures a real projects folder named by THESEUS_KANBAN_MEASURE")]
public class KanbanMeasureTests
{
    [Test]
    public void TheKanban_OnARealProjectsFolder_IsBuiltInTime_AndUnchangedGivesTheSameSignature()
    {
        string? folder = Environment.GetEnvironmentVariable("THESEUS_KANBAN_MEASURE");

        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            Assert.Ignore("Set THESEUS_KANBAN_MEASURE to a projects folder.");
        }

        MemorySettingsStore settings = new MemorySettingsStore();
        ProjectViewActions actions = new ProjectViewActions(_ => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { });
        List<ProjectFileReading> readings = new ProjectFileRepository().ReadAll(folder).Where(reading => reading.IsReadable).ToList();
        Stopwatch watch = Stopwatch.StartNew();
        List<KanbanProjectSource> sources = readings.Select(reading => new KanbanProjectSource(reading.Name, reading.File!.Title,
            ProjectViewModel.Build(reading, PiecesOfWork.Build(reading, _ => null, [], []), new LinkStatus([], []), [], settings, actions))).ToList();
        TimeSpan views = watch.Elapsed;
        KanbanViewModel kanban = KanbanViewModel.Build(sources, settings, _ => null, _ => { }, (_, _) => { });
        TimeSpan built = watch.Elapsed - views;
        KanbanViewModel again = KanbanViewModel.Build(sources, settings, _ => null, _ => { }, (_, _) => { });

        TestContext.Out.WriteLine($"projects {kanban.Rows.Count}, cards {kanban.Cards.Count()}");

        foreach (KanbanRowViewModel row in kanban.Rows)
        {
            TestContext.Out.WriteLine($"  {row.Title}: {row.Cards.Count()} cards ({row.CountsText}); "
                + string.Join(" ", row.Cells.Select(cell => $"{cell.Column.Name}={cell.Cards.Count}")));
        }

        TestContext.Out.WriteLine($"project views {views.TotalMilliseconds:F0} ms; kanban {built.TotalMilliseconds:F0} ms");

        Assert.That(built.TotalMilliseconds, Is.LessThan(300));
        Assert.That(again.Signature, Is.EqualTo(kanban.Signature));
    }
}
