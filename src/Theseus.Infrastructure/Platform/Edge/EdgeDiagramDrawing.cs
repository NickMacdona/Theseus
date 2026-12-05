using System.Diagnostics;
using Theseus.Model.Markdown;

namespace Theseus.Infrastructure.Platform.Edge;

/// <summary>
/// Draws diagrams in Microsoft Edge, run headless with no network: every host name fails to resolve and every request goes
/// to a proxy that is not there. One Edge run draws a whole batch, one batch at a time, in a profile of this drawing's own
/// that a later start of Theseus removes; a new profile for every batch made each one several times slower.
/// </summary>
public sealed class EdgeDiagramDrawing : IDiagramDrawing
{
    private readonly string _folder;
    private readonly Func<string?> _edge;
    private readonly TimeSpan _timeout;
    private readonly DiagramPage _page;
    private readonly DiagramResults _results = new();
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly string _profile;

    /// <summary>Creates the drawing.</summary>
    /// <param name="folder">The folder its pages and throwaway profiles are written in.</param>
    /// <param name="edge">Where msedge.exe is, or null when it is not installed.</param>
    /// <param name="timeout">How long one batch may take before Edge is stopped.</param>
    public EdgeDiagramDrawing(string folder, Func<string?> edge, TimeSpan timeout)
    {
        _folder = folder ?? throw new ArgumentNullException(nameof(folder));
        _edge = edge ?? throw new ArgumentNullException(nameof(edge));
        _timeout = timeout;
        _page = new DiagramPage(folder);
        _profile = Path.Combine(folder, "profiles", Guid.NewGuid().ToString("N"));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DiagramDrawing>> DrawAsync(IReadOnlyList<string> diagrams, DiagramStyle style, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(diagrams);

        if (diagrams.Count == 0)
        {
            return [];
        }

        string edge = _edge() ?? throw new DiagramDrawingUnavailableException("Microsoft Edge is not installed.");
        await _oneAtATime.WaitAsync(cancellation).ConfigureAwait(false);
        string page = string.Empty;

        try
        {
            RemoveLeftOverProfiles();
            page = _page.Write(diagrams, style);
            string dump = await RunAsync(edge, page, _profile, cancellation).ConfigureAwait(false);

            return _results.Read(dump, diagrams.Count);
        }
        finally
        {
            _oneAtATime.Release();
            Remove(page, string.Empty);
        }
    }

    /// <summary>The arguments Edge is run with for a page and a profile.</summary>
    public IReadOnlyList<string> ArgumentsFor(string page, string profile) =>
    [
        "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-sync",
        "--disable-background-networking", "--disable-component-update", "--disable-extensions", "--disable-default-apps",
        "--host-resolver-rules=MAP * ~NOTFOUND", "--proxy-server=127.0.0.1:9", "--proxy-bypass-list=<-loopback>",
        $"--user-data-dir={profile}", "--allow-file-access-from-files", "--virtual-time-budget=30000", "--dump-dom",
        new Uri(page).AbsoluteUri,
    ];

    private async Task<string> RunAsync(string edge, string page, string profile, CancellationToken cancellation)
    {
        ProcessStartInfo start = new(edge)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = _folder,
        };

        foreach (string argument in ArgumentsFor(page, profile))
        {
            start.ArgumentList.Add(argument);
        }

        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(_timeout);
        using Process process = Started(start);
        Task<string> output = process.StandardOutput.ReadToEndAsync(limit.Token);
        Task<string> errors = process.StandardError.ReadToEndAsync(limit.Token);

        try
        {
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);

            return await output.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            Stop(process);

            throw new DiagramDrawingUnavailableException($"Edge took longer than {_timeout.TotalSeconds:0} seconds to draw the diagrams.");
        }
        catch (OperationCanceledException)
        {
            Stop(process);

            throw;
        }
        finally
        {
            _ = errors.ContinueWith(_ => { }, TaskScheduler.Default);
        }
    }

    // Only the Edge this drawing started, with its own throwaway profile, is stopped.
    private static Process Started(ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start) ?? throw new DiagramDrawingUnavailableException("Microsoft Edge did not start.");
        }
        catch (System.ComponentModel.Win32Exception refused)
        {
            throw new DiagramDrawingUnavailableException($"Microsoft Edge did not start: {refused.Message}");
        }
    }

    private static void Stop(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
    }

    // Profiles an earlier start of Theseus left are removed, once they are surely no longer in use.
    private void RemoveLeftOverProfiles()
    {
        string profiles = Path.Combine(_folder, "profiles");

        if (!Directory.Exists(profiles))
        {
            return;
        }

        foreach (string left in Directory.EnumerateDirectories(profiles)
                     .Where(folder => !string.Equals(folder, _profile, StringComparison.OrdinalIgnoreCase)
                                      && Directory.GetLastWriteTimeUtc(folder) < DateTime.UtcNow.AddMinutes(-10)))
        {
            Remove(string.Empty, left);
        }
    }

    private static void Remove(string page, string profile)
    {
        try
        {
            if (page.Length > 0 && File.Exists(page))
            {
                File.Delete(page);
            }

            if (profile.Length > 0 && Directory.Exists(profile))
            {
                Directory.Delete(profile, recursive: true);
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
