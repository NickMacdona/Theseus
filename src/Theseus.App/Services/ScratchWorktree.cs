using System.IO;
using Theseus.Model.Worktrees;
using Theseus.Model.Launching;

namespace Theseus.App.Services;

/// <summary>Makes and removes a coding step's scratch worktree, detached at the commit its code is at.</summary>
public sealed class ScratchWorktree
{
    private readonly IGit _git;
    private readonly ScratchFolders _folders;

    /// <summary>Creates the worktrees' maker.</summary>
    public ScratchWorktree(IGit git, ScratchFolders folders)
    {
        _git = git;
        _folders = folders;
    }

    /// <summary>Whether the step has a scratch worktree now.</summary>
    public bool Exists(string builder) => Directory.Exists(_folders.For(builder));

    /// <summary>Makes the step's scratch worktree afresh; why it could not, or null.</summary>
    /// <param name="builder">The building card's key.</param>
    /// <param name="code">The step's code: its building card's working folder.</param>
    public string? Make(string builder, string code)
    {
        Remove(builder, code);
        Directory.CreateDirectory(_folders.Folder);

        GitResult made = _git.Run(code, "worktree", "add", "--detach", _folders.For(builder), "HEAD");

        return made.ExitCode == 0 ? null : $"git worktree add failed: {made.Error.Trim()}";
    }

    /// <summary>Removes the step's scratch worktree, if there is one, and what git still records of it.</summary>
    public void Remove(string builder, string code)
    {
        string folder = _folders.For(builder);

        if (Directory.Exists(folder))
        {
            _git.Run(code, "worktree", "remove", "--force", folder);

            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        _git.Run(code, "worktree", "prune");
    }
}
