namespace Theseus.Core.Streams;

public sealed record CloneInfo(string Name, string Path);

public sealed record PrepareOutcome(IReadOnlyList<PreparedWorktree> Ready, IReadOnlyList<string> Problems)
{
    public bool Succeeded => Problems.Count == 0;
}

/// <param name="Reason">Why it cannot be removed, or null when it can.</param>
public sealed record RemovalCandidate(string Repo, string Worktree, WorktreeState State, string? Reason)
{
    public bool CanRemove => Reason is null;
}

/// <param name="Kept">One line per worktree left in place, naming it and saying why.</param>
public sealed record RemovalOutcome(IReadOnlyList<string> Removed, IReadOnlyList<string> Kept);

/// <summary>A worktree in the worktrees folder whose card is archived, deleted, or never listed it.</summary>
public sealed record OrphanWorktree(string CardKey, string Repo, string Path, string Why);
