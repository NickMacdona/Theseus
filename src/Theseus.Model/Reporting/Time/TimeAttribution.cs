namespace Theseus.Model.Reporting.Time;

/// <summary>How a row of time was filed to its project and work item (SUGGESTIONS.md section 2, 2026-11-27).</summary>
public enum TimeAttribution
{
    /// <summary>Stamped on the line when it was written (7.3), so a later move or rename cannot re-file it.</summary>
    Recorded,

    /// <summary>Worked out from the board as it is today, for a line written before 7.3 stamped lines.</summary>
    Inferred,
}
