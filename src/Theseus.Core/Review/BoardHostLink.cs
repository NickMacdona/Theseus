namespace Theseus.Core.Review;

/// <summary>
/// Finds the host's own thread a mirrored board thread became, among the threads the card's watched
/// pull requests report: the same file, a line within the board thread's range, and a first comment
/// whose text equals the board thread's first mirrored comment once both are normalised as
/// <see cref="EchoFingerprints.Normalise"/> does. The pack's action is not asked for an id, so a
/// thread the host reflowed beyond that, or anchored elsewhere, is not found.
/// </summary>
public static class BoardHostLink
{
    /// <summary>The card's threads as shown, each mirrored one with the host thread it was matched to.</summary>
    /// <param name="kept">The card's threads as they are kept.</param>
    public static BoardCardView Linked(BoardCardView view, IReadOnlyList<BoardThread> kept, ReviewCardView? host)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(kept);

        return host is null || view.Threads.All(thread => thread.Mirror is null)
            ? view
            : view with
            {
                Threads = [.. view.Threads.Select(thread => kept.FirstOrDefault(held => held.Id == thread.Id) is { } held
                    ? thread with { HostThread = Find(held, host) }
                    : thread)],
            };
    }

    /// <returns>"host thread 900 on pull request 123", or null when none matches.</returns>
    public static string? Find(BoardThread thread, ReviewCardView? host)
    {
        ArgumentNullException.ThrowIfNull(thread);

        if (thread.Mirror is not { } mirror || host is null
            || thread.Comments.FirstOrDefault(comment => comment.Mirrored) is not { } first)
        {
            return null;
        }

        string text = EchoFingerprints.Normalise(first.Text);

        foreach (ReviewPullRequestView pullRequest in host.PullRequests.OrderBy(known => known.Id == mirror.PullRequestId ? 0 : 1))
        {
            foreach (ReviewThreadView reported in pullRequest.Threads)
            {
                if (reported.File is { } file
                    && string.Equals(file.TrimStart('/'), thread.File, StringComparison.OrdinalIgnoreCase)
                    && reported.Line >= thread.StartLine && reported.Line <= thread.EndLine
                    && reported.Comments.Count > 0
                    && EchoFingerprints.Normalise(reported.Comments[0].Text) == text)
                {
                    return $"host thread {reported.ThreadId} on pull request {pullRequest.Id}";
                }
            }
        }

        return null;
    }
}
