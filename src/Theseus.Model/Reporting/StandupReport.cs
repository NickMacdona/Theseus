namespace Theseus.Model.Reporting;

/// <summary>
/// The morning standup (1.10): for every work item the cards touched in the span, where it stands and what moved, by
/// project, then each project's progress. Built from records alone by <see cref="StandupBuilder"/>; shown, copied as text
/// and exported as Markdown without change, so the window, the clipboard and the file cannot disagree.
/// </summary>
/// <param name="Span">The span of time it covers.</param>
/// <param name="Zone">The zone its times are written in.</param>
/// <param name="Projects">The projects with movement, in board order, then the cards in no project.</param>
/// <param name="Notices">What the records cannot say for the span, such as ticks before the journal started.</param>
public sealed record StandupReport(StandupDay Span, TimeZoneInfo Zone, IReadOnlyList<StandupProject> Projects, IReadOnlyList<StandupLine> Notices);
