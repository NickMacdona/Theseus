using System.IO;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// Makes a project's overview report off the window's thread and shows it in the Report window, with Save as PDF; it
/// asks nothing to be accepted. On the UI thread.
/// </summary>
public sealed class OverviewDesk
{
    /// <summary>What the Report window says at its foot for an overview.</summary>
    public const string FootLine = "An overview report, made from the project's records: there is nothing to accept.";

    private readonly OverviewReport _report;
    private readonly OverviewPdf _pdf;
    private readonly Func<string, bool> _isStopped;
    private readonly Func<DateTimeOffset> _now;

    /// <summary>Creates the desk.</summary>
    /// <param name="report">Makes the report.</param>
    /// <param name="pdf">Saves it as PDF.</param>
    /// <param name="isStopped">Whether the user stopped a project, by its name.</param>
    /// <param name="now">The time now, in the user's time zone.</param>
    public OverviewDesk(OverviewReport report, OverviewPdf pdf, Func<string, bool> isStopped, Func<DateTimeOffset> now)
    {
        _report = report ?? throw new ArgumentNullException(nameof(report));
        _pdf = pdf ?? throw new ArgumentNullException(nameof(pdf));
        _isStopped = isStopped ?? throw new ArgumentNullException(nameof(isStopped));
        _now = now ?? throw new ArgumentNullException(nameof(now));
    }

    /// <summary>Shows a Report window; set by the app.</summary>
    public Action<ReportWindowViewModel>? Show { get; set; }

    /// <summary>Opens a file in its editor; set by the app.</summary>
    public Action<string> OpenFile { get; set; } = _ => { };

    /// <summary>Says why a report could not be made; set by the app.</summary>
    public Action<string> Notice { get; set; } = _ => { };

    /// <summary>Makes the report for a project and shows it.</summary>
    public async Task OpenAsync(OverviewRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        OverviewRequest stamped = request with { MadeAt = _now(), IsStopped = _isStopped(request.Reading.Name) };
        OverviewMade made;

        try
        {
            made = await Task.Run(() => _report.Make(stamped)).ConfigureAwait(true);
        }
        catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Notice($"The overview report for {request.File.Title} could not be written: {unwritten.Message}");

            return;
        }

        string title = $"{request.File.Title}: overview report";
        ReportWindowViewModel model = new(new ReportToRead(string.Empty, title, made.Path, FootLine, []),
            _ => null, (_, _) => new SendBackOutcome(null, string.Empty), OpenFile)
        {
            SaveAsPdf = () => _pdf.SaveAsync(made, title, CancellationToken.None),
        };
        Show?.Invoke(model);
        await model.LoadAsync(ReadText).ConfigureAwait(true);
    }

    /// <summary>The brief a session is told, to write the report's prose.</summary>
    public string BriefFor(OverviewRequest request) => _report.NotesBrief(request);

    private static string? ReadText(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (IOException)
        {
            return null;
        }
    }
}
