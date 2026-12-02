using System.Text.Json;
using Theseus.Model.Persistence;

namespace Theseus.Model.Projects;

/// <summary>
/// <c>reported-acceptances.json</c>: what sessions reported the owner said in their tabs, waiting for him to confirm on
/// the board (1.1e AC 28). One per workstream: a later report replaces an earlier one. Kept in Theseus's data folder.
/// </summary>
public sealed class ReportedAcceptanceStore
{
    private readonly GuardedFile _file;

    /// <summary>Creates a store over a file.</summary>
    public ReportedAcceptanceStore(string filePath, StoreHealth? health = null)
    {
        FilePath = filePath;
        _file = new GuardedFile(filePath, "the reported acceptances", StoreFailureMode.ReadOnly, health);
    }

    /// <summary>Where the reports are kept.</summary>
    public string FilePath { get; }

    /// <summary>Every report waiting, oldest first.</summary>
    public IReadOnlyList<ReportedAcceptance> Load() =>
        _file.Open(text => JsonSerializer.Deserialize<List<ReportedAcceptance>>(text, TheseusJson.Readable)) ?? [];

    /// <summary>The report waiting for a workstream, if any.</summary>
    public ReportedAcceptance? For(string project, string slug) =>
        Load().LastOrDefault(report => Matches(report, project, slug));

    /// <summary>Keeps a report, replacing any earlier one for the same workstream.</summary>
    public void Report(ReportedAcceptance report)
    {
        ArgumentNullException.ThrowIfNull(report);
        Write([.. Load().Where(existing => !Matches(existing, report.Project, report.Slug)), report]);
    }

    /// <summary>Removes a workstream's report, once confirmed or no longer true.</summary>
    public void Remove(string project, string slug) =>
        Write([.. Load().Where(existing => !Matches(existing, project, slug))]);

    private void Write(IReadOnlyList<ReportedAcceptance> reports) =>
        _file.Write(JsonSerializer.Serialize(reports, TheseusJson.Readable));

    private static bool Matches(ReportedAcceptance report, string project, string slug) =>
        string.Equals(report.Project, project, StringComparison.OrdinalIgnoreCase)
        && string.Equals(report.Slug, slug, StringComparison.OrdinalIgnoreCase);
}
