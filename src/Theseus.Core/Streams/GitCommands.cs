namespace Theseus.Core.Streams;

/// <summary>
/// Every argument list the stream feature can hand to git, after <c>-C &lt;repository&gt;</c>.
/// <see cref="GitRunner"/> runs nothing that is not built here. None of these may force, reset,
/// clean, push or delete a branch: a test invokes every member and checks. What the review of a card's
/// changes reads (merge base, changed files, one file's diff, a file's content) only reads.
/// </summary>
public static class GitCommands
{
    public const string Remote = "origin";

    public static IReadOnlyList<string> CurrentBranch() => ["symbolic-ref", "--short", "-q", "HEAD"];

    public static IReadOnlyList<string> Status() => ["status", "--porcelain=v1", "--untracked-files=normal"];

    public static IReadOnlyList<string> Upstream() =>
        ["rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{upstream}"];

    public static IReadOnlyList<string> AheadBehind() =>
        ["rev-list", "--left-right", "--count", "HEAD...@{upstream}"];

    public static IReadOnlyList<string> BranchExistsLocally(string branch) =>
        ["show-ref", "--verify", "--quiet", "refs/heads/" + Checked(branch)];

    /// <summary>Reads the remote-tracking ref only: no network.</summary>
    public static IReadOnlyList<string> BranchExistsOnRemote(string branch) =>
        ["show-ref", "--verify", "--quiet", $"refs/remotes/{Remote}/{Checked(branch)}"];

    public static IReadOnlyList<string> CheckBranchName(string branch) => ["check-ref-format", "--branch", Checked(branch)];

    /// <summary>The only network operation the feature performs.</summary>
    public static IReadOnlyList<string> FetchBranch(string branch) => ["fetch", "--no-tags", Remote, Checked(branch)];

    public static IReadOnlyList<string> AddWorktreeOnBranch(string path, string branch) =>
        ["worktree", "add", "--", CheckedPath(path), Checked(branch)];

    public static IReadOnlyList<string> AddWorktreeTrackingRemote(string path, string branch) =>
        ["worktree", "add", "--track", "-b", Checked(branch), "--", CheckedPath(path), $"{Remote}/{Checked(branch)}"];

    public static IReadOnlyList<string> AddWorktreeOnNewBranch(string path, string branch, string trunk) =>
        ["worktree", "add", "--no-track", "-b", Checked(branch), "--", CheckedPath(path), $"{Remote}/{Checked(trunk)}"];

    /// <summary>Git itself refuses this for a worktree with changes or untracked files; nothing here overrides that.</summary>
    public static IReadOnlyList<string> RemoveWorktree(string path) => ["worktree", "remove", "--", CheckedPath(path)];

    public static IReadOnlyList<string> ListWorktrees() => ["worktree", "list", "--porcelain"];

    public static IReadOnlyList<string> RemoteUrl() => ["config", "--get", $"remote.{Remote}.url"];

    public static IReadOnlyList<string> CommonDirectory() => ["rev-parse", "--path-format=absolute", "--git-common-dir"];

    public static IReadOnlyList<string> WorkTreeRoot() => ["rev-parse", "--path-format=absolute", "--show-toplevel"];

    public static IReadOnlyList<string> HeadCommit() => ["rev-parse", "--verify", "--quiet", "HEAD^{commit}"];

    /// <summary>Reads the remote-tracking ref only: no network.</summary>
    public static IReadOnlyList<string> RemoteBranchCommit(string branch) =>
        ["rev-parse", "--verify", "--quiet", $"refs/remotes/{Remote}/{Checked(branch)}^{{commit}}"];

    public static IReadOnlyList<string> MergeBase(string commit, string otherCommit) =>
        ["merge-base", Checked(commit), Checked(otherCommit)];

    public static IReadOnlyList<string> CommitDate(string commit) => ["log", "-1", "--format=%cI", Checked(commit), "--"];

    public static IReadOnlyList<string> ChangedFiles(string fromCommit, string toCommit) =>
        [.. ReadOnlyDiff, "-z", "--name-status", Checked(fromCommit), Checked(toCommit), "--"];

    public static IReadOnlyList<string> ChangedLineCounts(string fromCommit, string toCommit) =>
        [.. ReadOnlyDiff, "-z", "--numstat", Checked(fromCommit), Checked(toCommit), "--"];

    /// <summary>The worktree, staged or not, against its head.</summary>
    public static IReadOnlyList<string> UncommittedFiles() => [.. ReadOnlyDiff, "-z", "--name-status", "HEAD", "--"];

    public static IReadOnlyList<string> UncommittedLineCounts() => [.. ReadOnlyDiff, "-z", "--numstat", "HEAD", "--"];

    public static IReadOnlyList<string> UntrackedFiles() => ["ls-files", "--others", "--exclude-standard", "-z"];

    /// <param name="oldFile">The path the file had before, for a rename; else null.</param>
    public static IReadOnlyList<string> FileDiff(string fromCommit, string toCommit, string file, string? oldFile) =>
        [.. ReadOnlyDiff, "-U3", Checked(fromCommit), Checked(toCommit), "--", .. Files(file, oldFile)];

    public static IReadOnlyList<string> UncommittedFileDiff(string file, string? oldFile) =>
        [.. ReadOnlyDiff, "-U3", "HEAD", "--", .. Files(file, oldFile)];

    public static IReadOnlyList<string> FileSize(string commit, string file) => ["cat-file", "-s", Blob(commit, file)];

    public static IReadOnlyList<string> FileContent(string commit, string file) => ["cat-file", "blob", Blob(commit, file)];

    // No external diff driver and no text conversion filter: reading a diff must start no program of the repository's choosing.
    private static IReadOnlyList<string> ReadOnlyDiff => ["diff", "--no-ext-diff", "--no-textconv", "--no-color", "-M"];

    private static IReadOnlyList<string> Files(string file, string? oldFile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);

        return string.IsNullOrEmpty(oldFile) || oldFile == file ? [file] : [file, oldFile];
    }

    private static string Blob(string commit, string file)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);

        return $"{Checked(commit)}:{file}";
    }

    private static string Checked(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (name.StartsWith('-'))
        {
            throw new ArgumentException($"'{name}' starts with a hyphen, so git would read it as an option.", nameof(name));
        }

        return name;
    }

    private static string CheckedPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException($"'{path}' is not a full path.", nameof(path));
        }

        return path;
    }
}
