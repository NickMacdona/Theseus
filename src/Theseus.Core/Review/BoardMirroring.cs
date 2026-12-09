using System.Globalization;
using System.Text.Json.Nodes;
using Theseus.Core.Events;
using Theseus.Core.Pack;

namespace Theseus.Core.Review;

/// <summary>
/// Mirroring a board thread to the pull request host, through the loaded pack's
/// <see cref="ActionName"/> action and nothing else: the engine names no host. A thread can be
/// mirrored when that action is declared and the card watches an active pull request whose source
/// branch is the thread's branch in the thread's repository.
/// </summary>
public sealed class BoardMirroring
{
    public const string ActionName = "review.mirror-thread";

    public const int PayloadVersion = 1;

    private readonly PackAction? _action;
    private readonly string _noAction;
    private readonly IPackActionRunner _runner;
    private readonly ICardWatchList _watches;
    private readonly IPullRequestFeed _feed;
    private readonly ReviewCardLedger? _ledger;

    /// <param name="ledger">Where mirrored comment texts are remembered as sent from the card, so they are recognised when the host reports them back; null when no event source reports threads.</param>
    public BoardMirroring(PackBinding pack, IPackActionRunner runner, ICardWatchList watches, IPullRequestFeed feed, ReviewCardLedger? ledger)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(watches);
        ArgumentNullException.ThrowIfNull(feed);

        _action = pack is PackBinding.Loaded loaded
            ? loaded.Manifest.Actions.FirstOrDefault(action => action.Name == ActionName)
            : null;
        _noAction = pack switch
        {
            PackBinding.Loaded => $"The loaded pack declares no {ActionName} action.",
            PackBinding.Invalid => "The configured pack is invalid.",
            _ => $"No pack is configured, so there is no {ActionName} action.",
        };
        _runner = runner;
        _watches = watches;
        _feed = feed;
        _ledger = ledger;
    }

    public bool HasAction => _action is not null;

    public async Task<BoardMirrorTarget> TargetAsync(string card, BoardThread thread, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(thread);

        if (_action is null)
        {
            return BoardMirrorTarget.No(_noAction);
        }

        if (thread.Branch is not { Length: > 0 } branch)
        {
            return BoardMirrorTarget.No("The thread was made on a card with no branch.");
        }

        CardWatch? watch = _watches.Find(card);
        IReadOnlyList<PullRequestRecord> records = await _feed.RecordsAsync(cancellationToken).ConfigureAwait(false);
        PullRequestRecord? record = records
            .Where(known => known.State.Status == PullRequestStatus.Active
                            && watch is not null && watch.Watches(known)
                            && string.Equals(PullRequestUrl.BranchName(known.State.PullRequest.SourceBranch), branch, StringComparison.OrdinalIgnoreCase)
                            && string.Equals(known.State.Repo, thread.Repository, StringComparison.OrdinalIgnoreCase))
            .OrderBy(known => known.State.PullRequest.Id)
            .FirstOrDefault();

        return record is null
            ? BoardMirrorTarget.No($"This card watches no active pull request from {branch} in {thread.Repository}.")
            : new BoardMirrorTarget(record.State.PullRequest.Url, record.State.Repo, record.State.PullRequest.Id, null);
    }

    public Task<PackActionResult> RunAsync(string payload, CancellationToken cancellationToken) =>
        _action is null
            ? throw new InvalidOperationException(_noAction)
            : _runner.RunAsync(_action, payload, cancellationToken);

    /// <summary>Has the card's ledger hold the mirrored texts as sent from the card, so the host's echo of them is not delivered as new.</summary>
    public async Task RememberAsync(string card, IEnumerable<string> texts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (_ledger is null)
        {
            return;
        }

        await _ledger.LoadAsync([card], cancellationToken).ConfigureAwait(false);
        _ledger.Remember(card, texts.Select(EchoFingerprints.Of).OfType<string>(), now);
        await _ledger.SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>What the action reads on its standard input.</summary>
    /// <param name="comments">The comments to post: those not mirrored before.</param>
    public static string Payload(BoardMirrorTarget target, BoardThread thread, IReadOnlyList<BoardComment> comments)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(thread);
        ArgumentNullException.ThrowIfNull(comments);

        JsonArray posted = [];

        foreach (BoardComment comment in comments)
        {
            posted.Add(new JsonObject
            {
                ["id"] = comment.Id,
                ["author"] = BoardReviewText.AuthorWord(comment.Author),
                ["text"] = comment.Text,
                ["at"] = comment.AtUtc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            });
        }

        return new JsonObject
        {
            ["version"] = PayloadVersion,
            ["pullRequest"] = new JsonObject
            {
                ["url"] = target.PullRequestUrl,
                ["repo"] = target.Repo,
                ["id"] = target.PullRequestId,
            },
            ["thread"] = new JsonObject
            {
                ["id"] = thread.Id,
                ["hostThread"] = thread.Mirror?.ThreadUrl,
                ["file"] = thread.File,
                ["oldFile"] = thread.OldFile,
                ["side"] = BoardReviewText.Side(thread.Side),
                ["startLine"] = thread.StartLine,
                ["endLine"] = thread.EndLine,
                ["commit"] = thread.Commit,
                ["status"] = BoardReviewText.Status(thread.Status),
            },
            ["comments"] = posted,
        }.ToJsonString();
    }

    /// <summary>Each of the six ways an action can end, said apart from the others.</summary>
    public static BoardMirrorResult Describe(PackActionResult result, BoardMirrorTarget target) => result switch
    {
        PackActionResult.Ok ok => new BoardMirrorResult(true, "ok", $"Mirrored to pull request {target.PullRequestId}: {ok.Message}", ok.Url),
        PackActionResult.NotOk notOk => new BoardMirrorResult(false, "declined", $"Not mirrored: the pack's action declined: {notOk.Message}", notOk.Url),
        PackActionResult.UnexpectedOutput unexpected => new BoardMirrorResult(false, "unexpected-output",
            $"Not marked as mirrored: the pack's action exited 0 but did not answer as expected ({unexpected.Reason})"),
        PackActionResult.NonZeroExit failed => new BoardMirrorResult(false, "failed",
            $"Not mirrored: the pack's action failed with exit code {failed.ExitCode}{Said(failed.StandardError)}"),
        PackActionResult.TimedOut timedOut => new BoardMirrorResult(false, "timed-out",
            $"Not marked as mirrored: the pack's action did not finish within {timedOut.Timeout.TotalSeconds:0} seconds and was stopped"),
        PackActionResult.CouldNotStart notStarted => new BoardMirrorResult(false, "could-not-start",
            $"Not mirrored: the pack's action could not be started: {notStarted.Reason}"),
        _ => throw new ArgumentOutOfRangeException(nameof(result), result, "Unknown way for a pack action to end."),
    };

    private static string Said(string standardError) =>
        standardError.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() is { } first
            ? $": {first}"
            : string.Empty;
}
