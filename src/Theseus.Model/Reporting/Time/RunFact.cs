namespace Theseus.Model.Reporting.Time;

/// <summary>
/// One run from the ledger, kept apart from <see cref="TimeFact"/> because cost belongs to a run, not to a minute, so it
/// cannot be split by stage or issue (SUGGESTIONS.md section 2, changed by review).
/// </summary>
/// <param name="RunId">The run.</param>
/// <param name="Card">The card's key.</param>
/// <param name="CardTitle">What the card is called.</param>
/// <param name="Project">The project, or null.</param>
/// <param name="Start">When it started.</param>
/// <param name="End">When it ended.</param>
/// <param name="Day">The local day it started on.</param>
/// <param name="CostUsd">Its cost, or null when the run reported none: shown blank, never 0.</param>
/// <param name="Tokens">The tokens a limit counts: input, output and cache writes.</param>
/// <param name="Outcome">How it ended.</param>
public sealed record RunFact(
    Guid RunId,
    string Card,
    string CardTitle,
    string? Project,
    DateTimeOffset Start,
    DateTimeOffset End,
    DateOnly Day,
    decimal? CostUsd,
    long Tokens,
    string Outcome)
{
    /// <summary>The board row the card sits in, or null.</summary>
    public string? Area { get; init; }

    /// <summary>The work item the run was on, by name, or null.</summary>
    public string? WorkItem { get; init; }

    /// <summary>Its ISO week.</summary>
    public string Week => TimeFact.IsoWeekOf(Day);
}
