namespace Theseus.Core.Streams;

/// <summary>
/// Named git operations, each run as <c>git -C &lt;repository&gt; ...</c> with no window. Nothing
/// here forces, resets, cleans, pushes or deletes a branch; the argument lists are in <see cref="GitCommands"/>.
/// </summary>
public interface IGitRunner
{
    /// <summary>Null when the head is detached.</summary>
    Task<string?> CurrentBranchAsync(string repository, CancellationToken cancellationToken);

    Task<WorktreeStatus> StatusAsync(string repository, CancellationToken cancellationToken);

    /// <summary>Null when the branch has no upstream.</summary>
    Task<AheadBehind?> AheadBehindAsync(string repository, CancellationToken cancellationToken);

    Task<bool> BranchExistsLocallyAsync(string repository, string branch, CancellationToken cancellationToken);

    /// <summary>Whether the remote-tracking branch exists, as of the last fetch. Does not touch the network.</summary>
    Task<bool> BranchExistsOnRemoteAsync(string repository, string branch, CancellationToken cancellationToken);

    Task<bool> IsValidBranchNameAsync(string repository, string branch, CancellationToken cancellationToken);

    /// <exception cref="GitCommandException">The fetch failed.</exception>
    Task FetchBranchAsync(string repository, string branch, CancellationToken cancellationToken);

    /// <exception cref="GitCommandException">Git refused.</exception>
    Task AddWorktreeAsync(string repository, string path, WorktreeStart start, CancellationToken cancellationToken);

    /// <exception cref="GitCommandException">Git refused, for example because the worktree has changes or untracked files.</exception>
    Task RemoveWorktreeAsync(string repository, string path, CancellationToken cancellationToken);

    Task<IReadOnlyList<WorktreeEntry>> ListWorktreesAsync(string repository, CancellationToken cancellationToken);

    /// <summary>Null when the repository has no such remote.</summary>
    Task<string?> RemoteUrlAsync(string repository, CancellationToken cancellationToken);

    /// <summary>The first of <paramref name="trunkNames"/> the remote has, as of the last fetch, or null.</summary>
    Task<string?> DefaultTrunkAsync(string repository, IReadOnlyList<string> trunkNames, CancellationToken cancellationToken);

    /// <summary>The clone a worktree belongs to.</summary>
    Task<string> CloneOfAsync(string worktree, CancellationToken cancellationToken);

    /// <summary>The top folder of the worktree a folder is inside, or null when it is inside none.</summary>
    Task<string?> WorkTreeRootAsync(string folder, CancellationToken cancellationToken);

    /// <summary>The commit checked out, or null when the repository has no commit yet.</summary>
    Task<string?> HeadCommitAsync(string repository, CancellationToken cancellationToken);

    /// <summary>The commit the remote-tracking branch is at, as of the last fetch, or null when there is none.</summary>
    Task<string?> RemoteBranchCommitAsync(string repository, string branch, CancellationToken cancellationToken);

    /// <summary>Null when the two commits share no history.</summary>
    Task<string?> MergeBaseAsync(string repository, string commit, string otherCommit, CancellationToken cancellationToken);

    Task<DateTimeOffset> CommitDateAsync(string repository, string commit, CancellationToken cancellationToken);

    /// <summary>What changed between two commits, renames detected, as git's NUL-separated output.</summary>
    Task<GitChangeList> ChangedFilesAsync(string repository, string fromCommit, string toCommit, CancellationToken cancellationToken);

    /// <summary>What the worktree changes against its head, staged or not, and the files git does not track.</summary>
    Task<GitChangeList> UncommittedFilesAsync(string repository, CancellationToken cancellationToken);

    /// <summary>The unified diff of one file between two commits.</summary>
    /// <param name="oldFile">The path it had before, for a rename.</param>
    Task<string> FileDiffAsync(string repository, string fromCommit, string toCommit, string file, string? oldFile, CancellationToken cancellationToken);

    /// <summary>The unified diff of one file in the worktree against the head.</summary>
    Task<string> UncommittedFileDiffAsync(string repository, string file, string? oldFile, CancellationToken cancellationToken);

    /// <summary>The size in bytes of a file as a commit holds it, or null when the commit has no such file.</summary>
    Task<long?> FileSizeAsync(string repository, string commit, string file, CancellationToken cancellationToken);

    /// <summary>A file as a commit holds it, read as UTF-8, or null when the commit has no such file.</summary>
    Task<string?> FileContentAsync(string repository, string commit, string file, CancellationToken cancellationToken);
}

/// <summary>How a new worktree gets its branch.</summary>
public abstract record WorktreeStart(string Branch)
{
    public sealed record ExistingBranch(string Branch) : WorktreeStart(Branch);

    public sealed record TrackingRemote(string Branch) : WorktreeStart(Branch);

    public sealed record NewFromTrunk(string Branch, string Trunk) : WorktreeStart(Branch);
}
