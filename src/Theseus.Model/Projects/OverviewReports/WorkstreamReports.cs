using System.Globalization;
using Theseus.Model.Links;

namespace Theseus.Model.Projects;

/// <summary>
/// Finds each workstream's report and what became of it: the document its report-back link names, else the REPORT.md in
/// its records folder; confirmed, sent back, reported, written but not yet reported, or none.
/// </summary>
public sealed class WorkstreamReports
{
    private const string ReportFile = "REPORT.md";
    private readonly IReadOnlyList<Link> _links;
    private readonly OverviewReading _records;

    /// <summary>Creates the finder over the board's links and the records it reads.</summary>
    public WorkstreamReports(IReadOnlyList<Link> links, OverviewReading records)
    {
        _links = links ?? throw new ArgumentNullException(nameof(links));
        _records = records ?? throw new ArgumentNullException(nameof(records));
    }

    /// <summary>The report of the card working a row, whose records folder is given when it has one.</summary>
    public WorkstreamReport Of(string cardKey, string? recordsFolder)
    {
        Link? link = _links.LastOrDefault(each => each.Kind == LinkKind.ReportsBack && each.IsActive
                                                  && string.Equals(each.From, cardKey, StringComparison.OrdinalIgnoreCase));
        string? document = link?.Output ?? link?.LatestReport?.Document;
        string? kept = recordsFolder is null ? null : Path.Combine(recordsFolder, ReportFile);
        string? path = document ?? kept;
        string? text = path is null ? null : _records.Read(path);

        if (text is null)
        {
            return new WorkstreamReport(null, link?.LatestReport is null ? "no report yet" : "reported, but its document cannot be read", null);
        }

        if (link is { SatisfiedUtc: { } confirmed })
        {
            string? gap = new DeliveredCriteria(text).Criteria.Count == 0
                ? "its report has no `Delivers:` line, so confirming it ticked nothing"
                : null;

            return new WorkstreamReport(path, $"confirmed by the user on {confirmed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}", gap);
        }

        return link switch
        {
            { ReportIsRejected: true } => new WorkstreamReport(path, "sent back", null),
            { LatestReport: not null } => new WorkstreamReport(path, "reported, waiting for the user to confirm it", null),
            _ => new WorkstreamReport(path, "written, not yet reported back", null),
        };
    }
}
