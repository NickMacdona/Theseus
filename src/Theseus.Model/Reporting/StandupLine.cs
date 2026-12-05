namespace Theseus.Model.Reporting;

/// <summary>
/// One line of the morning standup (1.10). Every line names the record it came from, shown as its tooltip, so nothing in the
/// report is said without a source (criterion 16).
/// </summary>
/// <param name="Text">The line as it reads aloud, times as "at 15:47".</param>
/// <param name="Source">The record it came from, such as "work.jsonl: start_work APPS-1 at 14:16".</param>
/// <param name="Url">A link the line names, written out in the copied text.</param>
public sealed record StandupLine(string Text, string Source, string? Url = null);
