namespace Theseus.Tests.Architecture;

/// <summary>
/// The one place a test finds the repository and its projects. Tests that read source, markup or scripts ask this
/// rather than climbing folders from their own file, so moving or renaming a project changes one line here.
/// </summary>
public sealed class SourceTree
{
    private const string Solution = "Theseus.slnx";

    /// <summary>Finds the repository above the running test assembly.</summary>
    public SourceTree()
        : this(AppContext.BaseDirectory)
    {
    }

    /// <summary>Finds the repository above the given folder: the nearest one holding the solution file.</summary>
    public SourceTree(string start)
    {
        DirectoryInfo? folder = new(start);

        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, Solution)))
        {
            folder = folder.Parent;
        }

        Root = folder?.FullName ?? throw new DirectoryNotFoundException($"No {Solution} above {start}");
    }

    /// <summary>The repository's root folder.</summary>
    public string Root { get; }

    /// <summary>The desktop application's project folder: windows, markup, view models.</summary>
    public string App => Project("Theseus.App");

    /// <summary>The project holding all behaviour that needs no window.</summary>
    public string Core => Project("Theseus.Model");

    /// <summary>The project that implements the model's stores and ports.</summary>
    public string Infrastructure => Project("Theseus.Infrastructure");

    /// <summary>The hook every Claude Code session runs.</summary>
    public string Hook => Project("Theseus.Hook");

    /// <summary>The shim a terminal tab runs.</summary>
    public string Launcher => Project("Theseus.Launcher");

    /// <summary>Every test project folder under tests, the support library among them.</summary>
    public IReadOnlyList<string> TestProjects =>
        [.. Directory.GetDirectories(Path.Combine(Root, "tests")).Order(StringComparer.Ordinal)];

    /// <summary>A test project's folder, where checked-in baselines sit beside the tests that read them.</summary>
    public string TestProject(string name) => Path.Combine(Root, "tests", name);

    /// <summary>Every production project folder under src, whatever they are called.</summary>
    public IReadOnlyList<string> Projects =>
        [.. Directory.GetDirectories(Path.Combine(Root, "src")).Order(StringComparer.Ordinal)];

    /// <summary>The application's project file, named after its folder.</summary>
    public string AppProjectFile => Path.Combine(App, Path.GetFileName(App) + ".csproj");

    /// <summary>A path under the application's project folder.</summary>
    public string AppFile(params string[] path) => Path.Combine([App, .. path]);

    private string Project(string name) => Path.Combine(Root, "src", name);
}
