using Theseus.Model.Method;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Method;

/// <summary>Method folders for tests: this repository's own, and folders made of chosen files.</summary>
internal static class MethodFixtures
{
    /// <summary>This repository's method, read as the screen reads it.</summary>
    public static MethodBook Repo() => new MethodReading(new RepoFiles()).Read(new SourceTree().Root);

    /// <summary>A method folder holding just these files.</summary>
    public static MethodBook Of(params MethodFile[] files) => new MethodReading(new GivenFiles(files)).Read("<folder>");

    /// <summary>A file of this repository's method, by its path.</summary>
    public static MethodFile RepoFile(string path) =>
        new(path, File.ReadAllText(Path.Combine(new SourceTree().Root, path.Replace('/', Path.DirectorySeparatorChar))));

    private sealed class RepoFiles : IMethodFiles
    {
        public IReadOnlyList<MethodFile> Read(string folder)
        {
            IEnumerable<string> method = Directory.EnumerateFiles(Path.Combine(folder, "method"), "*.*", SearchOption.AllDirectories)
                .Where(path => path.EndsWith(".md", StringComparison.Ordinal) || path.EndsWith(".yaml", StringComparison.Ordinal));
            IEnumerable<string> skills = Directory.EnumerateFiles(Path.Combine(folder, "plugin", "skills"), "SKILL.md", SearchOption.AllDirectories);
            string[] hooks = [Path.Combine(folder, "plugin", "hooks", "hooks.json")];

            return [.. method.Concat(skills).Concat(hooks)
                .Select(path => new MethodFile(Path.GetRelativePath(folder, path).Replace('\\', '/'), File.ReadAllText(path)))
                .OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase)];
        }
    }

    private sealed class GivenFiles(IReadOnlyList<MethodFile> files) : IMethodFiles
    {
        public IReadOnlyList<MethodFile> Read(string folder) => files;
    }
}
