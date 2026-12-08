namespace Theseus.Core.Pack;

/// <summary>Starts a pack event source: a long-running process spoken to in lines of JSON.</summary>
public interface IPackProcessRunner
{
    /// <summary>
    /// Starts <paramref name="source"/> in its pack root. Each stderr line is passed to
    /// <paramref name="onLog"/>, as is any incomplete final stdout line, which is never yielded.
    /// Throws <see cref="PackProcessStartException"/> when the process cannot be started.
    /// </summary>
    Task<IPackProcess> StartAsync(
        PackEventSource source,
        IReadOnlyDictionary<string, string>? environment,
        Action<string> onLog,
        CancellationToken cancellationToken);
}

/// <summary>A running event source. Disposing it kills the process tree if it is still running.</summary>
public interface IPackProcess : IAsyncDisposable
{
    int ProcessId { get; }

    /// <summary>Completes with the exit code when the process exits, however it exits.</summary>
    Task<int> Exited { get; }

    /// <summary>Complete stdout lines, in order, until stdout closes. One reader only.</summary>
    IAsyncEnumerable<string> ReadLinesAsync(CancellationToken cancellationToken);

    /// <summary>Writes one line to stdin. <paramref name="json"/> must not contain a line break.</summary>
    Task WriteLineAsync(string json, CancellationToken cancellationToken);

    /// <summary>
    /// Closes stdin and waits up to <paramref name="gracePeriod"/> for the process to exit, then kills
    /// the whole process tree.
    /// </summary>
    Task<PackStopResult> StopAsync(TimeSpan gracePeriod, CancellationToken cancellationToken);
}

public enum PackStopResult
{
    Exited,
    Killed,
}

public sealed class PackProcessStartException(string command, string reason, Exception innerException)
    : Exception($"Could not start '{command}': {reason}", innerException)
{
    public string Command { get; } = command;

    public string Reason { get; } = reason;
}
