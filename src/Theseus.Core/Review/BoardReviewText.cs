using System.Globalization;
using System.Text;
using Theseus.Core.Events;

namespace Theseus.Core.Review;

/// <summary>
/// The words a session is given about a board thread: where it is, the picked lines, and the
/// owner's comment exactly as written. Location and facts, never an instruction.
/// </summary>
public static class BoardReviewText
{
    public const string InFile = "the whole thread is in the file named below.";

    /// <summary>"lines 40-44", "line 40", or "removed lines 40-44" for a thread on the old side.</summary>
    public static string Lines(BoardThread thread)
    {
        string side = thread.Side == BoardSide.Old ? "removed " : string.Empty;

        return thread.StartLine == thread.EndLine
            ? $"{side}line {thread.StartLine}"
            : $"{side}lines {thread.StartLine}-{thread.EndLine}";
    }

    public static string At(BoardThread thread) =>
        thread.Commit is { Length: > 0 } commit ? $"at commit {Commits.Short(commit)}" : "not committed yet";

    public static string Heading(BoardThread thread) =>
        $"Review thread {thread.Id} by the owner on {thread.File} {Lines(thread)} in {thread.Repository} {At(thread)}";

    /// <summary>The owner's comments not yet sent, with the picked lines after them.</summary>
    public static string Comments(BoardThread thread, IReadOnlyList<BoardComment> comments)
    {
        ArgumentNullException.ThrowIfNull(thread);
        ArgumentNullException.ThrowIfNull(comments);

        StringBuilder text = new(Heading(thread));

        if (comments.Count == 1)
        {
            text.Append(": ").Append(comments[0].Text);
        }
        else
        {
            text.Append(", ").Append(comments.Count).Append(" comments, oldest first:");

            foreach (BoardComment comment in comments)
            {
                text.Append("\n- ").Append(comment.Text);
            }
        }

        foreach (BoardSnapshotLine line in thread.Snapshot.Where(line => line.Picked))
        {
            text.Append('\n').Append(Numbered(thread, line));
        }

        return text.ToString();
    }

    public static string CommentsInFile(BoardThread thread, int count) =>
        $"{Heading(thread)}, {Count(count)}: too long for a message; {InFile}";

    /// <summary>For a thread sent again with nothing new on it.</summary>
    public static string WholeInFile(BoardThread thread) =>
        $"{Heading(thread)}, {Status(thread.Status)}, {Count(thread.Comments.Count)}; {InFile}";

    /// <summary>One message for several threads, each named with as much of its place as fits.</summary>
    public static string Several(IReadOnlyList<BoardThread> threads, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(threads);

        string start = $"{threads.Count} review threads by the owner on the board";
        string end = "; the threads are in the file named below.";
        string placed = $"{start}: {string.Join("; ", threads.Select(thread => $"{thread.Id} on {thread.File} {Lines(thread)}"))}{end}";
        string named = $"{start}: {string.Join(", ", threads.Select(thread => thread.Id))}{end}";

        return placed.Length <= maxLength ? placed : named.Length <= maxLength ? named : start + end;
    }

    /// <summary>Everything about one thread: its place, the snapshot and every comment, oldest first.</summary>
    public static string Whole(BoardThread thread)
    {
        ArgumentNullException.ThrowIfNull(thread);

        StringBuilder text = new();

        text.Append("Review thread ").Append(thread.Id).Append(" on the board, ").Append(Status(thread.Status)).Append('\n');
        text.Append("Repository: ").Append(thread.Repository).Append('\n');
        text.Append("File: ").Append(thread.File);

        if (thread.OldFile is { Length: > 0 } oldFile)
        {
            text.Append(" (renamed from ").Append(oldFile).Append(')');
        }

        text.Append('\n');
        text.Append("Lines: ").Append(Lines(thread)).Append(thread.Side == BoardSide.Old ? ", numbered as the file was before the change" : string.Empty).Append('\n');
        text.Append(thread.Commit is { Length: > 0 } commit
            ? $"Commit the diff was read at: {commit}"
            : $"Not committed when the diff was read; the worktree file's SHA-256 was {thread.ContentHash ?? "not taken (the file was deleted)"}").Append('\n');
        text.Append("The diff as it stood, picked lines marked with >:\n");

        foreach (BoardSnapshotLine line in thread.Snapshot)
        {
            text.Append(line.Picked ? "> " : "  ").Append(Numbered(thread, line)).Append('\n');
        }

        text.Append(thread.Comments.Count == 1 ? "1 comment:" : $"{thread.Comments.Count} comments, oldest first:");

        foreach (BoardComment comment in thread.Comments)
        {
            text.Append("\n- ")
                .Append(Author(comment.Author))
                .Append(", ")
                .Append(comment.AtUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture))
                .Append(": ")
                .Append(comment.Text);
        }

        return text.ToString();
    }

    public static string Author(BoardAuthor author) => author == BoardAuthor.Owner ? "the owner" : "the session";

    public static string AuthorWord(BoardAuthor author) => author == BoardAuthor.Owner ? "owner" : "session";

    public static string Status(BoardThreadStatus status) => status == BoardThreadStatus.Open ? "open" : "resolved";

    public static string Side(BoardSide side) => side == BoardSide.New ? "new" : "old";

    private static string Count(int comments) => comments == 1 ? "1 comment" : $"{comments} comments";

    private static string Numbered(BoardThread thread, BoardSnapshotLine line)
    {
        int? number = thread.Side == BoardSide.Old ? line.OldLine ?? line.NewLine : line.NewLine ?? line.OldLine;
        char mark = line.Kind switch
        {
            DiffLineKind.Added => '+',
            DiffLineKind.Removed => '-',
            _ => ' ',
        };

        return $"{number?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,4} {mark}{line.Text}";
    }
}
