using Theseus.Model.Stopping;
using Theseus.Model.Domain;

namespace Theseus.App.ViewModels;

/// <summary>
/// The slow parts of bringing the cards' lifecycles up to date, read off the window's thread: each card's handover
/// notes, and what each live session is doing.
/// </summary>
/// <param name="Handoffs">Each card's handover notes, by card key, with the workstream they were found for.</param>
/// <param name="Doing">What each live session is doing, in a line, by session id.</param>
public sealed record LifecycleReading(
    IReadOnlyDictionary<string, (Workstream Workstream, string Path)> Handoffs,
    IReadOnlyDictionary<string, string> Doing)
{
    /// <summary>Reads the handover notes of <paramref name="cards"/> and what each of the <paramref name="live"/> sessions is doing.</summary>
    public LifecycleReading(IEnumerable<(string Key, Workstream Workstream)> cards, IEnumerable<string> live, Func<string?, string> doing)
        : this(
            cards.DistinctBy(card => card.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(card => card.Key, card => (card.Workstream, HandoffPath.For(card.Workstream)), StringComparer.OrdinalIgnoreCase),
            live.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(id => id, id => doing(id), StringComparer.OrdinalIgnoreCase))
    {
    }

    /// <summary>What the session was read as doing, or null when it was not read.</summary>
    public string? DoingOf(string? sessionId) => sessionId is not null && Doing.TryGetValue(sessionId, out string? doing) ? doing : null;

    /// <summary>The handover notes found for <paramref name="workstream"/>, unless it has changed since they were read.</summary>
    public string? HandoffOf(string key, Workstream workstream) =>
        Handoffs.TryGetValue(key, out (Workstream Workstream, string Path) found) && ReferenceEquals(found.Workstream, workstream)
            ? found.Path
            : null;
}
