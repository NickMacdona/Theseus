using System.ComponentModel;
using System.Text;
using System.Text.Json;
using Theseus.Core.Abstractions;
using Theseus.Core.Launching;
using Theseus.Core.Terminal;

namespace Theseus.Launcher;

/// <summary>
/// Runs Claude Code in the shim's own console and decides what to do when it fails. A resume that
/// dies almost immediately means the transcript is gone, not that the work is: the session is
/// restarted once under a fresh identifier so the tab is never left holding a stale identifier.
///
/// A fork is never restarted that way. A fork that became a fresh session would look like the
/// parent's work carried on while holding none of it, so its failure is reported and the tab held.
/// The same goes for a wrapper or an executable that will not start: nothing else is started instead.
/// </summary>
public sealed class ClaudeProcessRunner
{
    /// <summary>How quickly a resume must fail to be treated as an unusable identifier rather than a real session ending.</summary>
    public static readonly TimeSpan RemintWindow = TimeSpan.FromSeconds(5);

    /// <summary>The exit code reported for a launch whose process could not be started at all.</summary>
    public const int CouldNotStart = 126;

    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly IProcessLauncher _launcher;
    private readonly ISessionIdFactory _sessionIds;
    private readonly ISystemClock _clock;
    private readonly string _argsDirectory;

    /// <summary>Creates the runner.</summary>
    /// <param name="argsDirectory">Where a wrapper's arguments file is written; the temporary folder when not given.</param>
    public ClaudeProcessRunner(
        IProcessLauncher launcher,
        ISessionIdFactory sessionIds,
        ISystemClock clock,
        string? argsDirectory = null)
    {
        _launcher = launcher;
        _sessionIds = sessionIds;
        _clock = clock;
        _argsDirectory = argsDirectory ?? Path.GetTempPath();
    }

    /// <summary>Runs the session described by <paramref name="spec"/> to completion.</summary>
    public ClaudeRunResult Run(LaunchSpec spec, ILaunchReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(reporter);

        try
        {
            return RunToCompletion(spec, reporter);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or ArgumentException or IOException
                                              or UnauthorizedAccessException)
        {
            string started = spec.Wrapper is { } wrapper ? $"the launch wrapper '{wrapper.Command}'" : $"'{spec.ClaudeExecutablePath}'";
            string failure = $"Could not start {started}: {exception.Message} Nothing was started in its place.";

            reporter.Failed(failure);

            return new ClaudeRunResult(spec.SessionId, CouldNotStart, HoldTab: true) { Failure = failure };
        }
    }

    private ClaudeRunResult RunToCompletion(LaunchSpec spec, ILaunchReporter reporter)
    {
        (int exitCode, TimeSpan elapsed) = RunOnce(spec, reporter);
        TimeSpan duration = elapsed;
        string? failure = null;

        if (spec.ForkFromSessionId is { } parent)
        {
            if (exitCode != 0 && elapsed < RemintWindow)
            {
                failure = $"The fork of session {parent} exited {exitCode} after {elapsed.TotalMilliseconds:F0} ms. No fresh session was started in its place.";
                reporter.Failed(failure);
            }
        }
        else if (spec.Mode == LaunchMode.Resume && exitCode != 0 && elapsed < RemintWindow)
        {
            LaunchSpec reminted = RemintedLaunch.For(spec, _sessionIds.Create());

            reporter.Reminted(spec.SessionId, reminted.SessionId,
                $"Resume exited {exitCode} after {elapsed.TotalMilliseconds:F0} ms.");

            (exitCode, elapsed) = RunOnce(reminted, reporter);
            duration += elapsed;
            spec = reminted;
        }

        reporter.Exited(spec.SessionId, exitCode, (long)duration.TotalMilliseconds);

        return new ClaudeRunResult(spec.SessionId, exitCode, exitCode != 0) { Failure = failure };
    }

    private (int ExitCode, TimeSpan Elapsed) RunOnce(LaunchSpec spec, ILaunchReporter reporter)
    {
        IReadOnlyList<string> claudeArguments = ClaudeArgumentBuilder.Build(spec);
        string? argsFile = spec.Wrapper is null ? null : WriteArgsFile(claudeArguments);

        try
        {
            ProcessStartRequest request = new(
                spec.Wrapper?.Command ?? spec.ClaudeExecutablePath,
                spec.Wrapper is { } wrapper ? wrapper.ArgumentsFor(spec.ClaudeExecutablePath, argsFile!) : claudeArguments,
                spec.WorkingDirectory)
            {
                Environment = spec.Environment,
            };

            DateTimeOffset startedUtc = _clock.UtcNow;

            // With a wrapper this is the wrapper's process and the wrapper's exit code, which stand
            // for Claude Code's: the wrapper is expected to wait for it and pass its code on.
            using IProcessHandle handle = _launcher.Start(request);
            reporter.Started(spec.SessionId, handle.ProcessId);

            int exitCode = handle.WaitForExit();

            return (exitCode, _clock.UtcNow - startedUtc);
        }
        finally
        {
            if (argsFile is not null)
            {
                File.Delete(argsFile);
            }
        }
    }

    /// <summary>
    /// The serialiser's default escaping writes every non-ASCII character as an escape, so the file is
    /// read the same whatever encoding the wrapper's shell assumes for a file with no byte-order mark.
    /// </summary>
    private string WriteArgsFile(IReadOnlyList<string> arguments)
    {
        Directory.CreateDirectory(_argsDirectory);

        string path = Path.Combine(_argsDirectory, $"theseus-args-{Guid.NewGuid():N}.json");

        File.WriteAllText(path, JsonSerializer.Serialize(arguments), Encoding);

        return path;
    }
}
