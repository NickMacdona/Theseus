using System.Globalization;
using System.Text;
using Theseus.Core.Events;

namespace Theseus.Core.Review;

/// <summary>The words a session is given about review threads. Facts with their identifiers, never instructions.</summary>
public static class ReviewText
{
    public static string Comment(StoredReviewPullRequest pullRequest, StoredReviewThread thread, StoredReviewComment comment) =>
        $"{CommentHeading(pullRequest, thread, comment)}: {comment.Text}";

    public static string CommentInFile(StoredReviewPullRequest pullRequest, StoredReviewThread thread, StoredReviewComment comment) =>
        $"{CommentHeading(pullRequest, thread, comment)}, is too long for a message; the whole thread is in the file named below.";

    public static string Resolved(StoredReviewPullRequest pullRequest, StoredReviewThread thread) =>
        Location(thread) is { Length: > 0 } where
            ? $"Review thread {thread.ThreadId} on pull request {pullRequest.Id} ({where}) was resolved."
            : $"Review thread {thread.ThreadId} on pull request {pullRequest.Id} was resolved.";

    /// <summary>The whole thread, every comment oldest first, with its file, line and commit.</summary>
    public static string Thread(StoredReviewPullRequest pullRequest, StoredReviewThread thread)
    {
        StringBuilder text = new(ThreadHeading(pullRequest, thread));

        text.Append(thread.Comments.Count == 1 ? ", 1 comment:" : $", {thread.Comments.Count} comments, oldest first:");

        foreach (StoredReviewComment comment in Ordered(thread))
        {
            text.Append('\n')
                .Append("- ")
                .Append(Author(comment))
                .Append(", ")
                .Append(comment.AtUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture))
                .Append(": ")
                .Append(comment.Text);
        }

        return text.ToString();
    }

    public static string ThreadInFile(StoredReviewPullRequest pullRequest, StoredReviewThread thread) =>
        $"{ThreadHeading(pullRequest, thread)}, {thread.Comments.Count} comments: too long for a message; the whole thread is in the file named below.";

    public static IEnumerable<StoredReviewComment> Ordered(StoredReviewThread thread) =>
        thread.Comments.OrderBy(comment => comment.AtUtc).ThenBy(comment => comment.Id);

    /// <summary>"src/File.cs line 42", "src/File.cs", or empty for a thread on the whole pull request.</summary>
    public static string Location(StoredReviewThread thread) =>
        (thread.File, thread.Line) switch
        {
            ({ Length: > 0 } file, { } line) => $"{file} line {line}",
            ({ Length: > 0 } file, null) => file,
            _ => string.Empty,
        };

    public static string Author(StoredReviewComment comment) =>
        comment.IsOwner
            ? comment.Author.Length > 0 ? $"the owner ({comment.Author})" : "the owner"
            : comment.Author.Length > 0 ? comment.Author : "someone unnamed";

    public static string Status(PullRequestThreadStatus status) => status == PullRequestThreadStatus.Open ? "open" : "resolved";

    private static string CommentHeading(StoredReviewPullRequest pullRequest, StoredReviewThread thread, StoredReviewComment comment)
    {
        string where = Location(thread) is { Length: > 0 } location ? $", {location}" : string.Empty;
        string by = comment.IsOwner ? "the owner" : Author(comment);

        return $"Review comment on pull request {pullRequest.Id} \"{pullRequest.Title}\"{where} (thread {thread.ThreadId}), by {by}";
    }

    private static string ThreadHeading(StoredReviewPullRequest pullRequest, StoredReviewThread thread)
    {
        string where = Location(thread) is { Length: > 0 } location ? $", {location}" : string.Empty;
        string commit = string.IsNullOrEmpty(thread.Commit) ? string.Empty : $", at commit {Commits.Short(thread.Commit)}";

        return $"Review thread {thread.ThreadId} on pull request {pullRequest.Id} \"{pullRequest.Title}\"{where}{commit}, {Status(thread.Status)}";
    }
}
