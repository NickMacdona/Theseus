using Theseus.Model.Projects;

namespace Theseus.Infrastructure.Platform.Edge;

/// <summary>
/// Prints a page to PDF in Microsoft Edge, headless and offline, as the diagrams are drawn. The page is written to a
/// folder of Theseus's own and removed once printed, so nothing but the PDF lands beside the report.
/// </summary>
public sealed class EdgePdfPrinting : IPdfPrinting
{
    private readonly string _folder;
    private readonly Func<string?> _edge;
    private readonly HeadlessEdge _run;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    /// <summary>Creates the printing.</summary>
    /// <param name="folder">The folder its pages and throwaway profiles are written in.</param>
    /// <param name="edge">Where msedge.exe is, or null when it is not installed.</param>
    /// <param name="timeout">How long one print may take before Edge is stopped.</param>
    public EdgePdfPrinting(string folder, Func<string?> edge, TimeSpan timeout)
    {
        _folder = folder ?? throw new ArgumentNullException(nameof(folder));
        _edge = edge ?? throw new ArgumentNullException(nameof(edge));
        _run = new HeadlessEdge(folder, timeout, "to print the PDF", reason => new PdfPrintingUnavailableException(reason));
    }

    /// <inheritdoc />
    public async Task PrintAsync(string html, string pdfPath, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(pdfPath);

        string edge = _edge() ?? throw new PdfPrintingUnavailableException("Microsoft Edge is not installed.");
        await _oneAtATime.WaitAsync(cancellation).ConfigureAwait(false);
        string run = Path.Combine(_folder, Guid.NewGuid().ToString("N"));
        string page = Path.Combine(run, "page.html");
        string printed = Path.Combine(run, "printed.pdf");

        try
        {
            Directory.CreateDirectory(run);
            await File.WriteAllTextAsync(page, html, cancellation).ConfigureAwait(false);
            await _run.RunAsync(edge, ArgumentsFor(page, Path.Combine(run, "profile"), printed), cancellation).ConfigureAwait(false);

            if (!File.Exists(printed) || new FileInfo(printed).Length == 0)
            {
                throw new PdfPrintingUnavailableException("Edge finished without printing the PDF.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(pdfPath))!);
            File.Copy(printed, pdfPath, overwrite: true);
        }
        catch (IOException written)
        {
            throw new PdfPrintingUnavailableException($"The PDF could not be written: {written.Message}", written);
        }
        catch (UnauthorizedAccessException refused)
        {
            throw new PdfPrintingUnavailableException($"The PDF could not be written: {refused.Message}", refused);
        }
        finally
        {
            _oneAtATime.Release();
            Remove(run);
        }
    }

    /// <summary>The arguments Edge is run with to print a page.</summary>
    public IReadOnlyList<string> ArgumentsFor(string page, string profile, string pdf) =>
        [.. _run.LockedDown(profile), "--no-pdf-header-footer", "--print-to-pdf-no-header", "--virtual-time-budget=10000",
            $"--print-to-pdf={pdf}", new Uri(page).AbsoluteUri];

    private static void Remove(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
