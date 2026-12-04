using System.Globalization;
using Theseus.Model.Links;

namespace Theseus.Model.Projects;

/// <summary>What a session is told of the owner's board actions that concern its card (1.1e AC 27a), and how events() lists them.</summary>
public static class OwnerEvents
{
    /// <summary>A proposal of its approved: the new card's name and key.</summary>
    public static string Approved(string proposalTitle, string cardTitle, string cardKey) =>
        $"The owner approved your proposal \"{proposalTitle}\" on the board: its card is {cardTitle} ({cardKey}).";

    /// <summary>A proposal of its rejected, with the owner's note.</summary>
    public static string Rejected(string proposalTitle, string? note) =>
        $"The owner rejected your proposal \"{proposalTitle}\" on the board{(string.IsNullOrWhiteSpace(note) ? "." : $": {note.Trim()}")}";

    /// <summary>A report to it, or a hand-over to it, confirmed.</summary>
    public static string Confirmed(LinkKind kind, string fromTitle, string? document, bool betweenSteps = false) =>
        kind == LinkKind.HandsOver
            ? $"The owner accepted {fromTitle}'s hand-over to you on the board{(document is null ? "." : $": {document}")}"
            : betweenSteps
                ? $"Theseus accepted {fromTitle}'s report to you, a report between steps whose checks agree{(document is null ? "." : $": {document}")}"
                : $"The owner confirmed {fromTitle}'s report to you on the board{(document is null ? "." : $": {document}")}";

    /// <summary>A start request of its allowed: the card was started (sessions-run-the-project item 14).</summary>
    public static string StartAllowed(string cardTitle) =>
        $"The owner allowed your request to start {cardTitle}, which they had paused: it has been started.";

    /// <summary>A start request of its refused, with the owner's note.</summary>
    public static string StartRefused(string cardTitle, string? note) =>
        $"The owner refused your request to start {cardTitle}: it stays paused{(string.IsNullOrWhiteSpace(note) ? "." : $": {note.Trim()}")}";

    /// <summary>A start request of its that no longer applies (item 15).</summary>
    public static string StartLapsed(string cardTitle, string why) =>
        $"Your request to start {cardTitle} no longer applies: {why}.";

    /// <summary>events()'s answer: each event with its time, oldest first, or that there is nothing new.</summary>
    public static string Describe(IReadOnlyList<OwnerEvent> events, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(zone);

        return events.Count == 0
            ? "Nothing new from the owner on the board since you last asked."
            : string.Join(Environment.NewLine, events.Select(owned =>
                $"{TimeZoneInfo.ConvertTime(owned.AtUtc, zone).ToString("d MMM HH:mm", CultureInfo.InvariantCulture)}: {owned.Text}"));
    }
}
