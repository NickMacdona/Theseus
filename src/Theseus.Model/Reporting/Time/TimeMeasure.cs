namespace Theseus.Model.Reporting.Time;

/// <summary>The columns the Time window can show (SUGGESTIONS.md section 2, measures table).</summary>
public enum TimeMeasure
{
    /// <summary>The owner at the card.</summary>
    Attended,

    /// <summary>Busy time summed across sessions.</summary>
    Machine,

    /// <summary>Time under no Jira issue.</summary>
    Untracked,

    /// <summary>The share of time under a Jira issue.</summary>
    Coverage,

    /// <summary>Time when at least one session was busy: a union, not a sum.</summary>
    Wall,

    /// <summary>Session-open time, the old day report's figure.</summary>
    Open,

    /// <summary>Cost from the ledger.</summary>
    Cost,

    /// <summary>Tokens from the ledger.</summary>
    Tokens,

    /// <summary>Ledger runs.</summary>
    Runs,
}
