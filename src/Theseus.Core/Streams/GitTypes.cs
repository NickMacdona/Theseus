namespace Theseus.Core.Streams;

public sealed record GitResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Succeeded => ExitCode == 0;

    /// <summary>What git said, for a message to the owner: its error output, else its output.</summary>
    public string Said => (string.IsNullOrWhiteSpace(StandardError) ? StandardOutput : StandardError).Trim();
}

/// <summary>Clean, or how many tracked files changed and how many files are untracked.</summary>
public sealed record WorktreeStatus(int Changed, int Untracked)
{
    public bool IsClean => Changed == 0 && Untracked == 0;

    public override string ToString() => IsClean ? "clean" : $"{Changed} changed, {Untracked} untracked";
}

public sealed record AheadBehind(int Ahead, int Behind)
{
    public override string ToString() => $"{Ahead} ahead, {Behind} behind";
}

/// <param name="Branch">The short branch name, or null for a detached head or a bare entry.</param>
public sealed record WorktreeEntry(string Path, string? Branch, bool IsBare)
{
    /// <summary>The first entry git lists is the clone itself, not a worktree added to it.</summary>
    public bool IsMain { get; init; }
}

/// <summary>Git's own listing of changed files, unparsed: <c>--name-status -z</c>, <c>--numstat -z</c> and, for a worktree, <c>ls-files --others -z</c>.</summary>
public sealed record GitChangeList(string NameStatus, string LineCounts, string Untracked);

/// <summary>Git could not be started: it is not installed or not on the path.</summary>
public sealed class GitNotFoundException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>A git command did not finish within its time.</summary>
public sealed class GitTimeoutException(string message) : Exception(message);

/// <summary>Git refused or failed; the message carries what git said.</summary>
public sealed class GitCommandException(string message, GitResult result) : Exception(message)
{
    public GitResult Result { get; } = result;
}
