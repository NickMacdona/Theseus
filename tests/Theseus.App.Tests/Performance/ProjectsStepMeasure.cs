using System.Diagnostics;
using Theseus.App.ViewModels;
using Theseus.Tests.ViewModels;

namespace Theseus.Tests.Performance;

/// <summary>
/// The refresh's projects step as the window's thread pays for it: a shell over a copy of the fixture, with no live
/// session, whose step reads untimed before each run, so only what it applies on the window's thread is timed.
/// </summary>
internal sealed class ProjectsStepMeasure : IDisposable
{
    private readonly string _stage;
    private readonly ShellFixture _shell;
    private readonly IReadingStep _step;
    private Action _apply = () => { };

    public ProjectsStepMeasure(DataFolderPaths paths)
    {
        _stage = Path.Combine(Path.GetTempPath(), "theseus-projects-step-" + Guid.NewGuid().ToString("N"));
        CopyFolder(paths.Root, Path.Combine(_stage, "data"));
        CopyFolder(paths.Plans, Path.Combine(_stage, "plans"));
        CopyFolder(paths.Projects, Path.Combine(_stage, "projects"));
        _shell = new ShellFixture(DateTimeOffset.Now, _stage);
        _shell.Shell.Refresh();
        Settle();
        _step = _shell.Shell.Reconcile.Steps.OfType<IReadingStep>().Single(step => step.Name == "projects");
    }

    /// <summary>The measure: each run applies a reading made untimed just before it.</summary>
    public Measure Measure(string name) => new(name, () => _apply()) { Before = () => _apply = _step.Prepare()() };

    public void Dispose()
    {
        _shell.Dispose();
        Directory.Delete(_stage, recursive: true);
    }

    // The project files are read off the thread and land through the dispatcher, which this runs until it goes quiet.
    private void Settle()
    {
        Stopwatch quiet = Stopwatch.StartNew();

        while (quiet.Elapsed < TimeSpan.FromMilliseconds(500))
        {
            if (_shell.Dispatcher.RunAll() > 0)
            {
                quiet.Restart();
            }

            Thread.Sleep(20);
        }
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);

        foreach (string file in Directory.EnumerateFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }

        foreach (string folder in Directory.EnumerateDirectories(from))
        {
            CopyFolder(folder, Path.Combine(to, Path.GetFileName(folder)));
        }
    }
}
