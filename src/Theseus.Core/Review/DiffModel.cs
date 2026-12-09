namespace Theseus.Core.Review;

public enum DiffFileStatus
{
    Added,
    Modified,
    Deleted,
    Renamed,
}

/// <summary>One changed file as the cheap listing gives it, before its diff is read.</summary>
/// <param name="Path">Where the file is now; for a deleted file, where it was.</param>
/// <param name="OldPath">Where it was before, for a rename.</param>
/// <param name="Added">Lines added, or null when git gives no count (a binary file, or a file git does not track).</param>
/// <param name="IsUntracked">A file in the worktree that git does not track yet.</param>
public sealed record DiffFileEntry(
    string Path,
    string? OldPath,
    DiffFileStatus Status,
    int? Added,
    int? Removed,
    bool IsBinary,
    bool IsUntracked = false);

public enum DiffLineKind
{
    Context,
    Added,
    Removed,
}

/// <param name="OldLine">The line's number before the change; null for an added line.</param>
/// <param name="NewLine">The line's number after the change; null for a removed line.</param>
/// <param name="NoNewlineAtEnd">The file ends at this line with no newline after it.</param>
public sealed record DiffLine(DiffLineKind Kind, int? OldLine, int? NewLine, string Text, bool NoNewlineAtEnd = false);

/// <param name="Header">The hunk's own line, <c>@@ -a,b +c,d @@ heading</c>.</param>
public sealed record DiffHunk(string Header, int OldStart, int NewStart, IReadOnlyList<DiffLine> Lines);

/// <summary>A parsed unified diff of one file.</summary>
/// <param name="TotalLines">How many diff lines the file has, whether or not all were kept.</param>
/// <param name="IsCapped">Only the first lines were kept: <see cref="DiffHunk.Lines"/> hold fewer than <paramref name="TotalLines"/>.</param>
public sealed record DiffBody(IReadOnlyList<DiffHunk> Hunks, bool IsBinary, int TotalLines, bool IsCapped)
{
    public static DiffBody Empty { get; } = new([], false, 0, false);

    public int KeptLines => Hunks.Sum(hunk => hunk.Lines.Count);
}

/// <summary>Which of a repository's two sets of changes a file or thread belongs to.</summary>
public enum DiffSet
{
    /// <summary>The branch's commits since its merge base with the trunk.</summary>
    Committed,

    /// <summary>What the worktree holds that no commit does.</summary>
    Uncommitted,
}

/// <summary>One file's diff, read on demand.</summary>
/// <param name="Commit">The head commit the diff was read at; null for the uncommitted set.</param>
/// <param name="ContentHash">For the uncommitted set, the SHA-256 of the file as the worktree holds it; null when it is deleted there.</param>
/// <param name="NotExpanded">Why the diff is not shown (binary, over the size limit), or null when it is.</param>
public sealed record DiffFile(
    string Repository,
    DiffSet Set,
    DiffFileEntry Entry,
    string? Commit,
    string? ContentHash,
    DiffBody Body,
    string? NotExpanded);

/// <param name="CommitDate">When the trunk's newest commit, as last fetched, was made.</param>
public sealed record DiffTrunk(string Name, string Commit, DateTimeOffset CommitDate);

/// <summary>What one repository of a card changes: the cheap listing only.</summary>
/// <param name="Head">The commit checked out in the worktree, or null when it could not be read.</param>
/// <param name="Problem">Why there is nothing, or less, to show for this repository; null when all was read.</param>
public sealed record DiffRepositoryChanges(
    string Name,
    string Worktree,
    string? Head,
    DiffTrunk? Trunk,
    string? MergeBase,
    IReadOnlyList<DiffFileEntry> Committed,
    IReadOnlyList<DiffFileEntry> Uncommitted,
    string? Problem);

public sealed record DiffRepositoryTarget(string Name, string Worktree);

/// <summary>What of a card can be diffed.</summary>
/// <param name="HasStream">Whether the repositories come from the card's stream; otherwise from its working directory.</param>
/// <param name="Nothing">Why the card has nothing to diff, or null when it has.</param>
public sealed record DiffTarget(string Card, string? Branch, bool HasStream, IReadOnlyList<DiffRepositoryTarget> Repositories, string? Nothing)
{
    public bool CanDiff => Nothing is null && Repositories.Count > 0;
}

/// <param name="MaxFileBytes">A file larger than this is listed but its diff is not read.</param>
/// <param name="MaxRenderedLines">The most diff lines kept for one file.</param>
public sealed record DiffLimits(long MaxFileBytes, int MaxRenderedLines)
{
    public const long DefaultMaxFileBytes = 1024 * 1024;

    public const int DefaultMaxRenderedLines = 20_000;

    public static DiffLimits Default { get; } = new(DefaultMaxFileBytes, DefaultMaxRenderedLines);
}
