namespace Theseus.Model.Attention;

/// <summary>How much time went on one issue over a range, on each clock, never added together.</summary>
/// <param name="Issue">The Jira issue.</param>
/// <param name="From">The start of the range.</param>
/// <param name="To">The end of the range.</param>
/// <param name="Attended">Time the person spent at a tab of a workstream while it was on this issue.</param>
/// <param name="Machine">Time sessions of a workstream spent working while it was on this issue.</param>
/// <param name="Workstreams">The workstreams that worked on it in the range.</param>
public sealed record IssueTime(
    string Issue,
    DateTimeOffset From,
    DateTimeOffset To,
    TimeSpan Attended,
    TimeSpan Machine,
    IReadOnlyList<string> Workstreams)
{
    /// <summary>
    /// Time the workstreams' sessions spent queued for a lock while on this issue (7.3): taken out of <see cref="Machine"/>
    /// and shown on its own, because a session waiting for the tests lock reads as busy.
    /// </summary>
    public TimeSpan LockWait { get; init; }

    /// <summary>The part of <see cref="Attended"/> spent in Theseus's own windows.</summary>
    public TimeSpan AttendedInTheseus { get; init; }

    /// <summary>The rest of <see cref="Attended"/>: at a terminal tab. Lines written before 7.3 have no source and were only ever terminal time.</summary>
    public TimeSpan AttendedInTerminal => Attended - AttendedInTheseus;
}
