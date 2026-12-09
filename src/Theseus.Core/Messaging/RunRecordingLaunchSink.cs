using System.Collections.Concurrent;
using Theseus.Core.Abstractions;
using Theseus.Core.Domain;

namespace Theseus.Core.Messaging;

/// <summary>
/// Keeps the run log true when a launch changes identity. A session is found by the identifier in
/// its run, so a remint that is not recorded leaves the new session unknown to everything that
/// looks a session up there, the tool server first of all.
/// </summary>
public sealed class RunRecordingLaunchSink : ILaunchEventSink
{
    private readonly ILaunchEventSink _inner;
    private readonly IRunLog _runs;
    private readonly ISystemClock _clock;
    private readonly Action<string, string, Guid>? _runChanged;
    private readonly ConcurrentDictionary<string, SessionRun> _launched = new(StringComparer.Ordinal);

    /// <param name="runChanged">Told the ticket, workstream and new run when a remint starts a run of its own.</param>
    public RunRecordingLaunchSink(
        ILaunchEventSink inner,
        IRunLog runs,
        ISystemClock clock,
        Action<string, string, Guid>? runChanged = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(clock);

        _inner = inner;
        _runs = runs;
        _clock = clock;
        _runChanged = runChanged;
    }

    /// <summary>Remembers the run a ticket was issued for, before its shim can report anything.</summary>
    public void Expect(string ticket, SessionRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        _launched[ticket] = run;
    }

    public void Forget(string ticket) => _launched.TryRemove(ticket, out _);

    /// <inheritdoc />
    public void ShimConnected(string ticket, int shimProcessId) => _inner.ShimConnected(ticket, shimProcessId);

    /// <inheritdoc />
    public void TicketRefused(string ticket, string reason) => _inner.TicketRefused(ticket, reason);

    /// <inheritdoc />
    public void TicketLapsed(string ticket, string workstreamKey)
    {
        Forget(ticket);
        _inner.TicketLapsed(ticket, workstreamKey);
    }

    /// <inheritdoc />
    public void Started(string ticket, StartedPayload payload) => _inner.Started(ticket, payload);

    /// <summary>
    /// Ends the run of the abandoned identifier and starts one for the new identifier, then tells
    /// the inner sink which run the ticket now belongs to so the ending lands on the right one.
    /// </summary>
    public void Reminted(string ticket, RemintedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        if (_launched.TryGetValue(ticket, out SessionRun? abandoned))
        {
            DateTimeOffset now = _clock.UtcNow;
            SessionRun reminted = abandoned with
            {
                Id = Guid.NewGuid(),
                ClaudeSessionId = payload.NewSessionId,
                LaunchMode = SessionLaunchMode.FirstRun,
                StartedUtc = now,
            };

            _runs.AppendEnd(new RunEnd(abandoned.Id, now, null, SessionExitReason.CrashedOrKilled));
            _runs.Append(reminted);
            _launched[ticket] = reminted;
            _runChanged?.Invoke(ticket, reminted.WorkstreamKey, reminted.Id);
        }

        _inner.Reminted(ticket, payload);
    }

    /// <inheritdoc />
    public void LaunchFailed(string ticket, string reason)
    {
        if (_launched.TryGetValue(ticket, out SessionRun? run))
        {
            _runs.AppendEnd(new RunEnd(run.Id, _clock.UtcNow, null, SessionExitReason.NeverStarted) { Failure = reason });
        }

        _inner.LaunchFailed(ticket, reason);
    }

    /// <inheritdoc />
    public void Exited(string ticket, ExitedPayload payload) => _inner.Exited(ticket, payload);

    /// <inheritdoc />
    public void Disconnected(string ticket)
    {
        Forget(ticket);
        _inner.Disconnected(ticket);
    }
}
