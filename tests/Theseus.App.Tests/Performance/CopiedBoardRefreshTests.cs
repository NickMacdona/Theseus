using System.Diagnostics;
using Theseus.Model.Diagnostics;
using Theseus.Tests.ViewModels;

namespace Theseus.Tests.Performance;

/// <summary>
/// Times the board's refresh and the switch to a project and back over a copy of a real data folder, its plans and its
/// projects, named by THESEUS_MEASURE_COPY (a folder holding data, plans and projects). No live session takes part.
/// </summary>
[TestFixture]
[Explicit("Measures a copy of a real board; run by hand with THESEUS_MEASURE_COPY set")]
public class CopiedBoardRefreshTests
{
    private const int Passes = 5;

    [Test]
    public void TheBoardsRefreshAndTheSwitchToAProject_AreTimedOverACopyOfARealBoard()
    {
        string? copy = Environment.GetEnvironmentVariable("THESEUS_MEASURE_COPY");
        Assume.That(copy, Is.Not.Null.And.Not.Empty, "THESEUS_MEASURE_COPY names the copy to measure");

        using ShellFixture fixture = new(DateTimeOffset.Now, copy);
        RecordingStepLog log = new();
        fixture.Shell.Steps = new StepTimer(TimeProvider.System, log);

        fixture.Shell.Refresh();
        Settle(fixture);
        log.Passes.Clear();

        List<double> refreshes = [];

        for (int pass = 0; pass < Passes; pass++)
        {
            refreshes.Add(Time(fixture.Shell.Refresh));
            Settle(fixture);
        }

        fixture.Shell.ReadOffThread = read => Task.Run(read);

        for (int pass = 0; pass < Passes; pass++)
        {
            fixture.Shell.Reconcile.RunInBackground().GetAwaiter().GetResult();
            Settle(fixture);
        }

        fixture.Shell.ReadOffThread = null;

        string project = Environment.GetEnvironmentVariable("THESEUS_MEASURE_PROJECT") ?? fixture.Shell.ProjectTabs.Select(tab => tab.Name).LastOrDefault() ?? string.Empty;
        double open = Time(() => fixture.Shell.OpenProject(project));
        Settle(fixture);
        double close = Time(fixture.Shell.CloseProject);
        Settle(fixture);

        TestContext.Out.WriteLine($"Refresh on the calling thread, ms: {string.Join(", ", refreshes.Select(each => each.ToString("0")))}");
        TestContext.Out.WriteLine($"Open project {project}: {open:0} ms; back to the board: {close:0} ms");

        foreach (string line in log.Passes)
        {
            TestContext.Out.WriteLine(line);
        }

        Assert.That(refreshes, Has.Count.EqualTo(Passes));
    }

    private static double Time(Action action)
    {
        Stopwatch watch = Stopwatch.StartNew();
        action();

        return watch.Elapsed.TotalMilliseconds;
    }

    private static void Settle(ShellFixture fixture)
    {
        Stopwatch quiet = Stopwatch.StartNew();

        while (quiet.Elapsed < TimeSpan.FromSeconds(1))
        {
            if (fixture.Dispatcher.RunAll() > 0)
            {
                quiet.Restart();
            }

            Thread.Sleep(20);
        }
    }
}
