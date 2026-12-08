using Theseus.Model.Projects;

namespace Theseus.Infrastructure.Persistence.Projects;

/// <summary>An overview report's records on disk: the project home's files and its reports, and the git repo around them.</summary>
public sealed class OverviewRecordFiles : IOverviewRecords
{
    /// <inheritdoc />
    public string? ReadText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> MarkdownFilesIn(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? [.. Directory.EnumerateFiles(folder, "*.md", SearchOption.TopDirectoryOnly).Order(StringComparer.OrdinalIgnoreCase)]
                : [];
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <inheritdoc />
    public void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
    }

    /// <inheritdoc />
    public bool HasRemote(string folder)
    {
        for (DirectoryInfo? at = new(folder); at is not null; at = at.Parent)
        {
            string git = Path.Combine(at.FullName, ".git");
            string? config = Directory.Exists(git) ? Path.Combine(git, "config") : File.Exists(git) ? WorktreeConfig(git) : null;

            if (config is not null)
            {
                return ReadText(config) is { } text && text.Contains("[remote \"", StringComparison.Ordinal);
            }
        }

        return false;
    }

    private string? WorktreeConfig(string gitFile)
    {
        string? pointer = ReadText(gitFile)?.Trim();

        if (pointer is null || !pointer.StartsWith("gitdir:", StringComparison.Ordinal))
        {
            return null;
        }

        string gitDir = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(gitFile)!, pointer["gitdir:".Length..].Trim()));
        string common = Path.Combine(gitDir, "commondir");
        string root = ReadText(common) is { } relative ? Path.GetFullPath(Path.Combine(gitDir, relative.Trim())) : gitDir;

        return Path.Combine(root, "config");
    }
}
