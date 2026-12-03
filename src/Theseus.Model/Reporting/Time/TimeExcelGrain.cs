namespace Theseus.Model.Reporting.Time;

/// <summary>What one row of the workbook's Rows sheet is.</summary>
public enum TimeExcelGrain
{
    /// <summary>One row per day per card, the default.</summary>
    DayPerCard,

    /// <summary>Every raw interval.</summary>
    Intervals,
}
