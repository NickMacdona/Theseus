namespace Theseus.Model.Links;

/// <summary>
/// Where a link stands. Never stored: it is worked out from the links and the cards on every
/// refresh, as a card's lifecycle is.
/// </summary>
public enum LinkState
{
    /// <summary>A link that names no document: it records who handed over to whom and holds nothing back.</summary>
    Lineage,

    /// <summary>A link whose document has not been written, or not reported.</summary>
    Waiting,

    /// <summary>A link whose writer has reported, waiting for the owner to confirm the report.</summary>
    Reported,

    /// <summary>
    /// A link whose writer ran after the link was made and stopped without reporting. Neutral:
    /// a clean stop at the end of a day is not an alarm.
    /// </summary>
    NoReportYet,

    /// <summary>
    /// As <see cref="NoReportYet"/>, but the writer has also been finished with: moved to Done,
    /// archived, or its last run ended unexpectedly. This one needs the owner.
    /// </summary>
    ReportLost,

    /// <summary>A link whose document the owner has accepted.</summary>
    Satisfied,

    /// <summary>A link whose latest report the owner rejected: it waits for a new report, and is not the owner's to act on meanwhile.</summary>
    Rejected,

    /// <summary>The card at one end was deleted or its plan file has gone. Shown, never acted on.</summary>
    CardMissing,
}
