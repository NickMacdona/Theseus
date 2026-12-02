namespace Theseus.App.ViewModels;

public sealed partial class ShellViewModel
{
    /// <summary>What was worked on today, written to a file and shown.</summary>
    public DayReportViewModel DayReport { get; }

    /// <summary>
    /// Reads the time records for the Time window, set by the application once the record files are known. Until then
    /// the window shows nothing rather than reading files of its own.
    /// </summary>
    public Func<Theseus.Model.Reporting.Time.TimeRange, Theseus.Model.Reporting.Time.TimeData>? TimeSource { get; set; }
}
