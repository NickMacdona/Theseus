using Theseus.Model.Attention;

namespace Theseus.Model.Reporting.Time;

/// <summary>
/// Everything the Time window reads, loaded once per refresh. About 17,000 lines load in well under a second, so nothing
/// is cached between refreshes (SUGGESTIONS.md section 2).
/// </summary>
/// <param name="Facts">Every interval.</param>
/// <param name="Runs">Every ledger run.</param>
/// <param name="Open">The old report's open time, for the days of the range asked for.</param>
/// <param name="Gaps">The stretches nothing was measured (7.3).</param>
/// <param name="Breaks">The changes of measurement method (7.3).</param>
public sealed record TimeData(
    IReadOnlyList<TimeFact> Facts,
    IReadOnlyList<RunFact> Runs,
    IReadOnlyList<OpenTime> Open,
    IReadOnlyList<AttentionGap> Gaps,
    IReadOnlyList<MethodBreak> Breaks)
{
    /// <summary>Nothing at all.</summary>
    public static TimeData Empty { get; } = new([], [], [], [], []);
}
