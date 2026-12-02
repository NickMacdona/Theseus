using Theseus.Model.Domain;
using Theseus.Model.Projects;

namespace Theseus.Model.Running;

/// <summary>
/// What a project's headless cards wait on the owner for: a tripped breaker, which only his Reset clears, and a run
/// stopped at a budget limit, which he can raise (Nigel, 2026-11-24).
/// </summary>
public static class HeadlessWaits
{
    /// <summary>A project's waits: those of the cards that answer to it, its scenario writers among them.</summary>
    /// <param name="project">The project's name.</param>
    /// <param name="cards">Every card on the board.</param>
    /// <param name="readings">The projects as last read, which place a writer.</param>
    /// <param name="stateOf">A card's headless state, by key, or null.</param>
    public static IReadOnlyList<WaitItem> ForProject(string project, IEnumerable<Workstream> cards, IReadOnlyList<ProjectFileReading> readings,
        Func<string, HeadlessCardState?> stateOf)
    {
        ArgumentNullException.ThrowIfNull(cards);

        return For(cards.Where(card => string.Equals(RoleProject.Of(card, readings), project, StringComparison.OrdinalIgnoreCase)), stateOf);
    }

    /// <summary>The waits, one per card at most.</summary>
    /// <param name="cards">The project's cards.</param>
    /// <param name="stateOf">A card's headless state, by key, or null.</param>
    public static IReadOnlyList<WaitItem> For(IEnumerable<Workstream> cards, Func<string, HeadlessCardState?> stateOf)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(stateOf);

        var waits = new List<WaitItem>();

        foreach (var card in cards)
        {
            if (card.Breaker is { } trip)
            {
                waits.Add(new WaitItem(WaitKind.ResetBreaker, $"Its last runs: {trip.Detail}", [])
                {
                    CardKey = card.Key,
                    Subject = card.Title,
                    Since = trip.TrippedUtc,
                    AndStart = card.Role != WorkstreamRole.None,
                });

                continue;
            }

            if (stateOf(card.Key) is { IsRunning: false, QueuePosition: null, Last: { Outcome: RunOutcome.StoppedAtLimit, IsHandoffRun: false } last })
            {
                waits.Add(new WaitItem(WaitKind.RaiseBudget,
                    last.LimitDetail ?? "It stopped at a limit.", [])
                {
                    CardKey = card.Key,
                    Subject = card.Title,
                });
            }
        }

        return waits;
    }
}
