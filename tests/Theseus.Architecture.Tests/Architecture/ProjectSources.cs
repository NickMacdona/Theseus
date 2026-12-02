namespace Theseus.Tests.Architecture;

/// <summary>A project's own C# files, leaving out what the build generates under obj and bin.</summary>
public sealed class ProjectSources
{
    /// <summary>Reads every C# file under a project folder.</summary>
    public ProjectSources(string projectFolder)
    {
        string root = new SourceTree(projectFolder).Root;

        Files = [.. Directory.EnumerateFiles(projectFolder, "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(Path.GetRelativePath(projectFolder, path)))
            .Order(StringComparer.Ordinal)
            .Select(path => new CSharpCode(path, Path.GetRelativePath(root, path)))];
    }

    /// <summary>The files, in path order.</summary>
    public IReadOnlyList<CSharpCode> Files { get; }

    private static bool IsBuildOutput(string relative)
    {
        string first = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];

        return first is "obj" or "bin";
    }
}
