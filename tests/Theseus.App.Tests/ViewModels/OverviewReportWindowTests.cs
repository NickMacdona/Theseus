using Theseus.App.ViewModels;
using Theseus.Model.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>An overview report opens in the Report window with nothing to accept, and Save as PDF beside it.</summary>
[TestFixture]
public class OverviewReportWindowTests
{
    private static async Task<ReportWindowViewModel> Overview(Func<Task<string>>? saveAsPdf)
    {
        ReportWindowViewModel window = new(new ReportToRead(string.Empty, "Widget: overview report", @"C:\home\overview\OVERVIEW.md",
            OverviewDesk.FootLine, []), _ => null, (_, _) => new SendBackOutcome(null, string.Empty), _ => { })
        {
            SaveAsPdf = saveAsPdf,
        };
        await window.LoadAsync(_ => "# Widget: project overview\n");

        return window;
    }

    [Test]
    public async Task AnOverview_OffersNoAccept_AndSaysThereIsNothingToAccept()
    {
        ReportWindowViewModel window = await Overview(() => Task.FromResult("x"));

        Assert.That((window.CanDecide, window.FootLine), Is.EqualTo((false, OverviewDesk.FootLine)));
    }

    [Test]
    public async Task SaveAsPdf_SaysWhereThePdfWent()
    {
        ReportWindowViewModel window = await Overview(() => Task.FromResult(@"C:\home\overview\OVERVIEW.pdf"));

        await window.SaveAsPdfCommand.ExecuteAsync(null);

        Assert.That(window.Notice, Is.EqualTo(@"Saved as PDF: C:\home\overview\OVERVIEW.pdf"));
    }

    [Test]
    public async Task SaveAsPdf_WithNothingToPrintWith_SaysWhy()
    {
        ReportWindowViewModel window = await Overview(() => throw new PdfPrintingUnavailableException("Microsoft Edge is not installed."));

        await window.SaveAsPdfCommand.ExecuteAsync(null);

        Assert.That(window.Notice, Is.EqualTo("The PDF was not saved: Microsoft Edge is not installed."));
    }

    [Test]
    public async Task AReport_FromALink_OffersNoSaveAsPdf()
    {
        ReportWindowViewModel window = await Overview(null);

        Assert.That((window.HasSaveAsPdf, window.SaveAsPdfCommand.CanExecute(null)), Is.EqualTo((false, false)));
    }
}
