namespace Theseus.Core.Events;

public enum PullRequestFactKind
{
    Merged,
    Abandoned,
    TargetMoved,
    ChecksPassed,
    ChecksFailed,
    ChecksStale,
    HasConflicts,
    ConflictsCleared,
}

/// <summary>Something that became true of a pull request between two of its states.</summary>
/// <param name="Record">The pull request as the ledger holds it once the fact is true.</param>
/// <param name="AtBaseline">The fact held the first time the pull request was ever seen.</param>
public sealed record PullRequestFact(PullRequestFactKind Kind, PullRequestRecord Record, bool AtBaseline)
{
    public PullRequestState State => Record.State;

    /// <summary>The commit the fact is about: the merge, the target's new tip, or the head the checks speak of.</summary>
    public string Commit => Kind switch
    {
        PullRequestFactKind.Merged => State.MergeCommit ?? State.HeadCommit,
        PullRequestFactKind.TargetMoved => State.TargetHeadCommit,
        _ => State.HeadCommit,
    };

    /// <summary>
    /// The same for every sighting of the same fact about the same pull request and commit. A
    /// subscriber is handed a fact again when an earlier attempt to pass it on failed, and keys
    /// what it records on this.
    /// </summary>
    public string DedupeKey => $"{Kind}:{Record.Key}@{Commit.ToLowerInvariant()}";

    /// <summary>The fact in words, with its identifiers. Never an instruction.</summary>
    public string Text() => PullRequestFactText.For(this);
}
