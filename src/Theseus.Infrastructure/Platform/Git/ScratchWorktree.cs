using Theseus.Model.Worktrees;
using Theseus.Model.Domain;
using Theseus.Model.Launching;

namespace Theseus.Infrastructure.Platform.Git;

/// <summary>
/// Makes and removes coding steps' scratch worktrees, detached at the commit a step's code is at. A scratch worktree is
/// removed through the repository that owns it, read from its own <c>.git</c> file, so its removal never depends on
/// which folder its step works in now.
/// </summary>
public sealed class ScratchWorktree : IScratchWorktrees
{
    private readonly IGit _git;
    private readonly ScratchFolders _folders;

    /// <summary>Creates the worktrees' maker.</summary>
    public ScratchWorktree(IGit git, ScratchFolders folders)
    {
        _git = git;
        _folders = folders;
    }

    /// <summary>
    /// The folder a step's scratch worktree copies: the first of the building card's folders that is a linked git
    /// worktree, its own. Never its working folder as such, often a notes folder inside a large repository, nor a primary
    /// clone. Null when it has none.
    /// </summary>
    public string? SourceOf(Workstream builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.AddDirectories.Append(builder.WorkingDirectory).FirstOrDefault(IsLinkedWorktree);
    }

    /// <inheritdoc />
    public bool Exists(string builder) => Directory.Exists(_folders.For(builder));

    /// <summary>The building cards whose scratch worktrees are there now.</summary>
    public IReadOnlyList<string> Builders() =>
        Directory.Exists(_folders.Folder) ? [.. Directory.EnumerateDirectories(_folders.Folder).Select(Path.GetFileName).OfType<string>()] : [];

    /// <inheritdoc />
    public string? Make(string builder, string code)
    {
        Remove(builder);
        Directory.CreateDirectory(_folders.Folder);

        GitResult made = _git.Run(code, "worktree", "add", "--detach", _folders.For(builder), "HEAD");

        if (made.ExitCode == 0)
        {
            return null;
        }

        Remove(builder);

        return $"git worktree add failed: {made.Error.Trim()}";
    }

    /// <inheritdoc />
    public void Remove(string builder)
    {
        string folder = _folders.For(builder);

        if (!Directory.Exists(folder))
        {
            return;
        }

        string? repository = OwningRepository(folder);

        if (repository is not null)
        {
            _git.Run(repository, "worktree", "remove", "--force", "--force", folder);
        }

        DeleteTree(folder);

        if (repository is not null)
        {
            _git.Run(repository, "worktree", "prune");
        }
    }

    /// <inheritdoc />
    public void RemoveAllBut(Func<string, bool> keep)
    {
        ArgumentNullException.ThrowIfNull(keep);

        foreach (string builder in Builders().Where(builder => !keep(builder)))
        {
            Remove(builder);
        }

        if (Directory.Exists(_folders.Folder) && !Directory.EnumerateFileSystemEntries(_folders.Folder).Any())
        {
            Directory.Delete(_folders.Folder);
        }
    }

    // A linked worktree's .git is a file; a repository's own is a folder.
    private static bool IsLinkedWorktree(string folder) =>
        !string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, ".git"));

    // A linked worktree's .git file reads "gitdir: <repository>\.git\worktrees\<name>".
    private static string? OwningRepository(string folder)
    {
        string link = Path.Combine(folder, ".git");

        if (!File.Exists(link) || File.ReadAllText(link).Trim() is not { } text || !text.StartsWith("gitdir:", StringComparison.Ordinal))
        {
            return null;
        }

        DirectoryInfo entry = new DirectoryInfo(Path.GetFullPath(text["gitdir:".Length..].Trim(), folder));

        return entry.Parent is { Name: "worktrees", Parent: { Name: ".git", Parent: { } repository } } ? repository.FullName : null;
    }

    // Git keeps its objects read-only, which a plain recursive delete refuses.
    private static void DeleteTree(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(folder, recursive: true);
    }
}
