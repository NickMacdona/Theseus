namespace Theseus.Core.Events;

public enum ChecksVerdict
{
    /// <summary>The pull request has no build checks, so nothing is said about its validation.</summary>
    None,
    Pending,
    Passed,
    Failed,

    /// <summary>Green that is not current: a pass against another commit, or a build check that expired.</summary>
    Stale,
}

/// <summary>
/// What a pull request's build checks say about its current commit. Policy checks (reviewer counts,
/// merge requirements) are left out: they read failed on a healthy open pull request.
/// </summary>
/// <param name="NeedsConfirming">
/// The verdict rests only on a pass against a commit other than the head. The head a host reports
/// can trail a push by a few seconds, so this is believed once a second poll says the same.
/// </param>
public sealed record ChecksReading(ChecksVerdict Verdict, bool NeedsConfirming)
{
    public static ChecksReading Of(PullRequestState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        List<PullRequestCheck> builds = [.. state.BuildChecks];

        if (builds.Count == 0)
        {
            return new ChecksReading(ChecksVerdict.None, false);
        }

        if (builds.Any(check => check.State == PullRequestCheckState.Failed && IsCurrent(check, state)))
        {
            return new ChecksReading(ChecksVerdict.Failed, false);
        }

        if (builds.Any(check => check.State == PullRequestCheckState.Expired))
        {
            return new ChecksReading(ChecksVerdict.Stale, false);
        }

        // A failure against an older commit says nothing about the current one.
        if (builds.Any(check => check.State is PullRequestCheckState.Pending or PullRequestCheckState.Failed))
        {
            return new ChecksReading(ChecksVerdict.Pending, false);
        }

        return builds.Any(check => !IsCurrent(check, state))
            ? new ChecksReading(ChecksVerdict.Stale, true)
            : new ChecksReading(ChecksVerdict.Passed, false);
    }

    /// <summary>A build check that names no commit is taken to have run against the head: the source knows no better.</summary>
    public static bool IsCurrent(PullRequestCheck check, PullRequestState state) =>
        check.Commit is null || Commits.Same(check.Commit, state.HeadCommit);

    /// <summary>Whether any build check has finished, whatever it ran against.</summary>
    public static bool HasResults(PullRequestState state) =>
        state.BuildChecks.Any(check => check.State is PullRequestCheckState.Passed or PullRequestCheckState.Failed);

    /// <summary>Whether any build check has finished against the head.</summary>
    public static bool HasCurrentResults(PullRequestState state) =>
        state.BuildChecks.Any(check => (check.State is PullRequestCheckState.Passed or PullRequestCheckState.Failed) && IsCurrent(check, state));
}
