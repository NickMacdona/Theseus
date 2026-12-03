using Theseus.Model.Domain;
using Theseus.Model.Running;

namespace Theseus.Model.Reporting.Time;

/// <summary>The ledger's runs as <see cref="RunFact"/> rows, with titles and areas from the board.</summary>
public static class RunFactBuilder
{
    /// <summary>One fact per ledger run, on the local day it started.</summary>
    public static IReadOnlyList<RunFact> Build(IReadOnlyList<RunRecord> runs, IReadOnlyList<Workstream> cards, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(zone);

        Dictionary<string, Workstream> byKey = cards.GroupBy(card => card.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        return
        [
            .. runs.Select(run =>
            {
                Workstream? card = byKey.GetValueOrDefault(run.Workstream);

                return new RunFact(
                    run.RunId,
                    run.Workstream,
                    card?.Title ?? run.Workstream,
                    run.Project ?? card?.Project,
                    run.StartedUtc,
                    run.EndedUtc,
                    DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(run.StartedUtc, zone).DateTime),
                    run.CostUsd,
                    run.Tokens.Counted,
                    run.Outcome.ToString())
                {
                    Area = card?.Area,
                    WorkItem = run.Piece,
                };
            }),
        ];
    }
}
