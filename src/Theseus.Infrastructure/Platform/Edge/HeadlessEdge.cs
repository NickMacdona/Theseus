using System.Diagnostics;

namespace Theseus.Infrastructure.Platform.Edge;

/// <summary>
/// Runs Microsoft Edge headless with no network: every host name fails to resolve and every request goes to a proxy
/// that is not there. Only the Edge it started, with its own throwaway profile, is ever stopped.
/// </summary>
public sealed class HeadlessEdge
{
    private readonly string _folder;
    private readonly TimeSpan _timeout;
    private readonly string _doing;
    private readonly Func<string, Exception> _failure;

    /// <summary>Creates the runner.</summary>
    /// <param name="folder">The folder Edge runs in.</param>
    /// <param name="timeout">How long one run may take before Edge is stopped.</param>
    /// <param name="doing">What Edge is run for, as "to draw the diagrams", for the reason given when it takes too long.</param>
    /// <param name="failure">Makes the exception that says, in plain words, why Edge could not do its work.</param>
    public HeadlessEdge(string folder, TimeSpan timeout, string doing, Func<string, Exception> failure)
    {
        _folder = folder ?? throw new ArgumentNullException(nameof(folder));
        _timeout = timeout;
        _doing = doing ?? throw new ArgumentNullException(nameof(doing));
        _failure = failure ?? throw new ArgumentNullException(nameof(failure));
    }

    /// <summary>The arguments every run starts with: headless, offline, in the given profile.</summary>
    public IReadOnlyList<string> LockedDown(string profile) =>
    [
        "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-sync",
        "--disable-background-networking", "--disable-component-update", "--disable-extensions", "--disable-default-apps",
        "--host-resolver-rules=MAP * ~NOTFOUND", "--proxy-server=127.0.0.1:9", "--proxy-bypass-list=<-loopback>",
        $"--user-data-dir={profile}",
    ];

    /// <summary>Runs Edge with the arguments and returns what it wrote to its output.</summary>
    public async Task<string> RunAsync(string edge, IReadOnlyList<string> arguments, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        ProcessStartInfo start = new(edge)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = _folder,
        };

        foreach (string argument in arguments)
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

            throw _failure($"Edge took longer than {_timeout.TotalSeconds:0} seconds {_doing}.");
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

    private Process Started(ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start) ?? throw _failure("Microsoft Edge did not start.");
        }
        catch (System.ComponentModel.Win32Exception refused)
        {
            throw _failure($"Microsoft Edge did not start: {refused.Message}");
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
}
