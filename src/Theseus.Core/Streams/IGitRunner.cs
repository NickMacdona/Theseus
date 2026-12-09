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
}

/// <summary>How a new worktree gets its branch.</summary>
public abstract record WorktreeStart(string Branch)
{
    public sealed record ExistingBranch(string Branch) : WorktreeStart(Branch);

    public sealed record TrackingRemote(string Branch) : WorktreeStart(Branch);

    public sealed record NewFromTrunk(string Branch, string Trunk) : WorktreeStart(Branch);
}
