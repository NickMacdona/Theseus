namespace Theseus.Core.Streams;

public enum WorktreeOrigin
{
    AlreadyThere,
    LocalBranch,
    RemoteBranch,
    NewFromTrunk,
}

public sealed record PreparedWorktree(string Repo, string Path, string Branch, WorktreeOrigin Origin, string? Trunk = null);

/// <summary>A worktree could not be made, or one in its place is not the card's; nothing was changed.</summary>
public sealed class StreamRefusedException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Makes sure one repository has the card's worktree, without touching anything already there.</summary>
public sealed class WorktreePreparer(IGitRunner git)
{
    /// <exception cref="StreamRefusedException">The worktree cannot be made, or the place holds something else.</exception>
    public async Task<PreparedWorktree> PrepareAsync(
        string clone, string repo, string worktree, string branch, IReadOnlyList<string> trunkNames, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clone);
        ArgumentException.ThrowIfNullOrWhiteSpace(worktree);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);

        if (!await git.IsValidBranchNameAsync(clone, branch, cancellationToken).ConfigureAwait(false))
        {
            throw new StreamRefusedException($"'{branch}' is not a valid branch name.");
        }

        IReadOnlyList<WorktreeEntry> worktrees = await git.ListWorktreesAsync(clone, cancellationToken).ConfigureAwait(false);

        if (worktrees.FirstOrDefault(entry => StreamPaths.Same(entry.Path, worktree)) is { } there)
        {
            return there.Branch == branch
                ? new PreparedWorktree(repo, worktree, branch, WorktreeOrigin.AlreadyThere)
                : throw new StreamRefusedException(
                    $"The worktree {worktree} is on {there.Branch ?? "a detached head"}, not on the card's branch {branch}. It was left as it is: switch it back, or remove it, before starting the card.");
        }

        if (Directory.Exists(worktree) && Directory.EnumerateFileSystemEntries(worktree).Any())
        {
            throw new StreamRefusedException(
                $"{worktree} already exists and is not a worktree of {clone}. It was left as it is.");
        }

        if (worktrees.FirstOrDefault(entry => entry.Branch == branch) is { } holder)
        {
            throw new StreamRefusedException(
                $"The branch {branch} of {repo} is already checked out at {holder.Path}, and git allows a branch in one worktree only.");
        }

        PreparedWorktree prepared;

        if (await git.BranchExistsLocallyAsync(clone, branch, cancellationToken).ConfigureAwait(false))
        {
            await AddAsync(clone, worktree, new WorktreeStart.ExistingBranch(branch), cancellationToken).ConfigureAwait(false);
            prepared = new PreparedWorktree(repo, worktree, branch, WorktreeOrigin.LocalBranch);
        }
        else if (await git.BranchExistsOnRemoteAsync(clone, branch, cancellationToken).ConfigureAwait(false))
        {
            await AddAsync(clone, worktree, new WorktreeStart.TrackingRemote(branch), cancellationToken).ConfigureAwait(false);
            prepared = new PreparedWorktree(repo, worktree, branch, WorktreeOrigin.RemoteBranch);
        }
        else
        {
            string trunk = await git.DefaultTrunkAsync(clone, trunkNames, cancellationToken).ConfigureAwait(false)
                           ?? throw new StreamRefusedException(
                               $"{repo} has none of {string.Join(", ", trunkNames)} on {GitCommands.Remote}, so there is no trunk to make {branch} from.");

            try
            {
                await git.FetchBranchAsync(clone, trunk, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is GitCommandException or GitTimeoutException)
            {
                throw new StreamRefusedException(
                    $"{GitCommands.Remote}/{trunk} of {repo} could not be fetched, so {branch} was not made from a trunk that may be stale: {exception.Message}",
                    exception);
            }

            await AddAsync(clone, worktree, new WorktreeStart.NewFromTrunk(branch, trunk), cancellationToken).ConfigureAwait(false);
            prepared = new PreparedWorktree(repo, worktree, branch, WorktreeOrigin.NewFromTrunk, trunk);
        }

        string? actual = await git.CurrentBranchAsync(worktree, cancellationToken).ConfigureAwait(false);

        return actual == branch
            ? prepared
            : throw new StreamRefusedException(
                $"git made {worktree}, but it is on {actual ?? "a detached head"}, not {branch}.");
    }

    private async Task AddAsync(string clone, string worktree, WorktreeStart start, CancellationToken cancellationToken)
    {
        try
        {
            await git.AddWorktreeAsync(clone, worktree, start, cancellationToken).ConfigureAwait(false);
        }
        catch (GitCommandException exception)
        {
            throw new StreamRefusedException($"git would not make the worktree {worktree}: {exception.Result.Said}", exception);
        }
    }
}
