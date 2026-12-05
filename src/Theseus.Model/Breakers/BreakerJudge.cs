using Theseus.Model.Domain;
using Theseus.Model.Running;

namespace Theseus.Model.Breakers;

/// <summary>
/// Reads a card's runs since its last reset and says whether a breaker trips. Only the owner's Reset clears a trip, and
/// a reset starts the count again, which is why the caller passes only the runs since then.
/// </summary>
public static class BreakerJudge
{
    /// <summary>The breaker that trips after the latest run, or null.</summary>
    /// <param name="runs">The card's runs since its last reset, in any order.</param>
    /// <param name="settings">The thresholds.</param>
    /// <param name="now">Now, for the trip's time.</param>
    public static BreakerTrip? After(IEnumerable<RunRecord> runs, BreakerSettings settings, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(settings);

        List<RunRecord> recent = runs.Where(run => !run.IsHandoffRun).OrderByDescending(run => run.EndedUtc).ToList();

        if (recent.Count == 0)
        {
            return null;
        }

        RunRecord last = recent[0];

        if (last.Outcome == RunOutcome.OverTime)
        {
            return new BreakerTrip(BreakerKind.OverTime,
                $"Stopped: its last run was still going after {Minutes(last.EndedUtc - last.StartedUtc)}, past its time limit, so Theseus ended it. Look at what it was doing, then resume it.",
                now);
        }

        if (InARow(recent, settings.Crashes, run => run.Outcome is RunOutcome.Crashed or RunOutcome.FailedStart))
        {
            return new BreakerTrip(BreakerKind.Crashes,
                $"Paused: it crashed or failed to start {settings.Crashes} times in a row{Last(last)}. Fix the cause, then resume it.", now);
        }

        if (last.Error is { Length: > 0 } error
            && InARow(recent, settings.SameError, run => string.Equals(run.Error, error, StringComparison.Ordinal)))
        {
            return new BreakerTrip(BreakerKind.SameError,
                $"Paused: its last {settings.SameError} runs stopped on the same error: {error.TrimEnd('.')}. Fix the cause, then resume it.", now);
        }

        if (InARow(recent, settings.NoProgress, run => !run.MadeProgress))
        {
            return new BreakerTrip(BreakerKind.NoProgress,
                $"Paused after {settings.NoProgress} runs with no progress (no commit, record, tick or report). Give it clearer instructions, then resume it.", now);
        }

        return null;
    }

    private static bool InARow(List<RunRecord> newestFirst, int count, Func<RunRecord, bool> test) =>
        count > 0 && newestFirst.Count >= count && newestFirst.Take(count).All(test);

    private static string Last(RunRecord run) => run.Error is { Length: > 0 } error ? $" (last: {error})" : string.Empty;

    private static string Minutes(TimeSpan span) => $"{(int)span.TotalMinutes} minutes";
}
