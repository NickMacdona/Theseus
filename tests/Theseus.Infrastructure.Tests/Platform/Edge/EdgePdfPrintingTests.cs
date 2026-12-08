using System.Text;
using Theseus.Infrastructure.Platform.Edge;
using Theseus.Model.Projects;

namespace Theseus.Tests.Platform.Edge;

/// <summary>A page printed to PDF by the Edge on this machine, offline, leaving nothing but the PDF behind.</summary>
[TestFixture]
[NonParallelizable]
public class EdgePdfPrintingTests
{
    private string _folder = null!;

    [SetUp]
    public void MakeFolder() => _folder = Path.Combine(Path.GetTempPath(), "theseus-pdf-" + Guid.NewGuid().ToString("N"));

    [TearDown]
    public void RemoveFolder()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Test]
    public async Task APage_PrintsToAPdf_AndItsWorkingFilesAreRemoved()
    {
        string edge = new EdgeExecutable().Find() ?? throw new InconclusiveException("Microsoft Edge is not installed here.");
        string work = Path.Combine(_folder, "work");
        string pdf = Path.Combine(_folder, "out", "OVERVIEW.pdf");

        await new EdgePdfPrinting(work, () => edge, TimeSpan.FromMinutes(2))
            .PrintAsync("<!DOCTYPE html><html><body><h1>Overview</h1><p>Selectable words.</p></body></html>", pdf, CancellationToken.None);

        Assert.That(Encoding.ASCII.GetString(File.ReadAllBytes(pdf)[..5]), Is.EqualTo("%PDF-"));
        Assert.That(Directory.EnumerateFileSystemEntries(work), Is.Empty);
    }

    [Test]
    public void ThePrint_RunsOffline_WithNoHeaderOrFooter()
    {
        IReadOnlyList<string> arguments = new EdgePdfPrinting(_folder, () => null, TimeSpan.FromSeconds(5))
            .ArgumentsFor(Path.Combine(_folder, "page.html"), Path.Combine(_folder, "profile"), Path.Combine(_folder, "out.pdf"));

        Assert.That(arguments, Does.Contain("--host-resolver-rules=MAP * ~NOTFOUND").And.Contain("--proxy-server=127.0.0.1:9")
            .And.Contain("--no-pdf-header-footer").And.Contain($"--print-to-pdf={Path.Combine(_folder, "out.pdf")}"));
    }

    [Test]
    public void WithNoEdge_ItSaysSo_InPlainWords()
    {
        EdgePdfPrinting printing = new(_folder, () => null, TimeSpan.FromSeconds(5));

        PdfPrintingUnavailableException refused = Assert.ThrowsAsync<PdfPrintingUnavailableException>(
            () => printing.PrintAsync("<html></html>", Path.Combine(_folder, "x.pdf"), CancellationToken.None))!;

        Assert.That(refused.Message, Is.EqualTo("Microsoft Edge is not installed."));
    }
}
