using Theseus.Model.Abstractions;
using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>The stores the project cards and views are drawn from, read at one refresh, off the window's thread when it can.</summary>
/// <param name="HandIns">Each card's latest hand-in.</param>
/// <param name="RunStarts">When each card's latest run started.</param>
/// <param name="Acceptances">The owner's spec acceptances.</param>
/// <param name="Reported">The acceptances already told to their sessions.</param>
public sealed record ProjectStoreReading(
    IReadOnlyDictionary<string, CardEvent> HandIns,
    IReadOnlyDictionary<string, DateTimeOffset> RunStarts,
    IReadOnlyList<SpecAcceptance> Acceptances,
    IReadOnlyList<ReportedAcceptance> Reported)
{
    /// <summary>Nothing read: no project is readable, so none is needed.</summary>
    public static ProjectStoreReading Empty { get; } = new(
        new Dictionary<string, CardEvent>(), new Dictionary<string, DateTimeOffset>(), [], []);

    /// <summary>Reads the stores.</summary>
    public ProjectStoreReading(ShellStores stores, IRunLog runs)
        : this(stores.CardEvents.LatestHandIns(), LatestStarts(runs), stores.Acceptances.Load(), stores.Reported.Load())
    {
    }

    private static Dictionary<string, DateTimeOffset> LatestStarts(IRunLog runs) =>
        runs.Read().GroupBy(run => run.WorkstreamKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Max(run => run.StartedUtc), StringComparer.OrdinalIgnoreCase);
}
