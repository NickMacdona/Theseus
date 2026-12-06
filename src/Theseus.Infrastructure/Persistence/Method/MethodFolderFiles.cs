using Theseus.Model.Method;

namespace Theseus.Infrastructure.Persistence.Method;

/// <summary>Reads a method folder's files: everything Markdown or YAML under <c>method/</c>, the skills and the hooks.</summary>
public sealed class MethodFolderFiles : IMethodFiles
{
    private static readonly string[] MethodKinds = ["*.md", "*.yaml", "*.yml"];

    /// <inheritdoc />
    public IReadOnlyList<MethodFile> Read(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);

        if (!Directory.Exists(folder))
        {
            return [];
        }

        List<string> paths = [];
        string method = Path.Combine(folder, "method");
        string skills = Path.Combine(folder, "plugin", "skills");
        string hooks = Path.Combine(folder, "plugin", "hooks", "hooks.json");

        if (Directory.Exists(method))
        {
            paths.AddRange(MethodKinds.SelectMany(kind => Directory.EnumerateFiles(method, kind, SearchOption.AllDirectories)));
        }

        if (Directory.Exists(skills))
        {
            paths.AddRange(Directory.EnumerateFiles(skills, "SKILL.md", SearchOption.AllDirectories));
        }

        if (File.Exists(hooks))
        {
            paths.Add(hooks);
        }

        return [.. paths
            .Select(path => Read(folder, path))
            .OfType<MethodFile>()
            .OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase)];
    }

    private static MethodFile? Read(string folder, string path)
    {
        try
        {
            return new MethodFile(Path.GetRelativePath(folder, path).Replace(Path.DirectorySeparatorChar, '/'), File.ReadAllText(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
