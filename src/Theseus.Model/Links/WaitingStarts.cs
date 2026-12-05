using Theseus.Model.Domain;

namespace Theseus.Model.Links;

/// <summary>
/// Which of the cards a Start was asked for are still waiting on an input. They are held back and
/// asked about rather than launched: a fresh session with nothing to read costs 42k-71k tokens to open
/// and can only go looking for a document that does not exist yet.
/// </summary>
public static class WaitingStarts
{
    /// <summary>The workstreams among these that wait on an input not yet accepted.</summary>
    public static IReadOnlyList<Workstream> Among(IReadOnlyList<Workstream> workstreams, LinkStatus status)
    {
        ArgumentNullException.ThrowIfNull(workstreams);
        ArgumentNullException.ThrowIfNull(status);

        return [.. workstreams.Where(workstream => status.ReadinessOf(workstream.Key) == CardReadiness.Waiting)];
    }

    /// <summary>What the strip says about the held cards.</summary>
    public static string Summary(IReadOnlyList<Workstream> held, LinkStatus status)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(status);

        if (held.Count == 0)
        {
            return string.Empty;
        }

        if (held.Count == 1)
        {
            return $"{held[0].Title} cannot start until the cards it takes input from finish ({On(held[0], status)}). Start it anyway, or skip it.";
        }

        return $"{held.Count} cards cannot start until the cards they take input from finish: "
               + $"{string.Join(", ", held.Select(workstream => $"{workstream.Title} ({On(workstream, status)})"))}. Start them anyway, or skip them.";
    }

    private static string On(Workstream workstream, LinkStatus status) =>
        "on " + string.Join(", ", status.WaitingOn(workstream.Key).Select(key => status.Card(key)?.Title ?? key));
}
