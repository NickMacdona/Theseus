using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Domain;
using Theseus.Core.Persistence;
using Theseus.Core.Transcripts;

namespace Theseus.Core.AgentTime;

/// <summary>A card as the tracker needs it: its key and the session it would resume.</summary>
public sealed record TrackedCard(string Key, string? CurrentSessionId);

/// <summary>One transcript's measured time: a session's own, or one sub-agent's.</summary>
/// <param name="Why">For a sub-agent, the tool call that made it count, or that it only read.</param>
/// <param name="Running">A sub-agent not marked finished whose last line is recent; its last stretch runs to now.</param>
/// <param name="Silences">The silences longer than the limit on the clock, none of them in <paramref name="Spans"/>.</param>
public sealed record MeasuredSource(
    string SessionId,
    string? AgentId,
    string? AgentType,
    string? Description,
    string Group,
    bool Counted,
    string Why,
    bool Running,
    DateTimeOffset? FirstUtc,
    DateTimeOffset? LastUtc,
    IReadOnlyList<UtcSpan> Spans,
    IReadOnlyList<UtcSpan> Silences)
{
    public bool IsSubAgent => AgentId is not null;
}

/// <param name="Measuring">The card has a session whose transcript has never been measured to its end.</param>
public sealed record CardMeasureSnapshot(
    string CardKey,
    bool Measuring,
    int SessionsToMeasure,
    int SessionsMeasured,
    long BytesRead,
    IReadOnlyList<MeasuredSource> Sources);

/// <summary>
/// Measures agent time per card from transcripts, without keeping a line. The card's current
/// session arrives through the follower's pump; every session of the card, the current one
/// included, is also replayed once from its first line in the background, which is how earlier
/// sessions are measured and how lines lost to a crash are recovered. Each transcript remembers
/// the offset it was measured to, so a line that arrives by both routes, or twice, counts once.
/// Disposing it cancels the replay in progress and returns once nothing more will be written.
/// </summary>
public sealed class AgentTimeTracker : ITranscriptObserver, IAsyncDisposable
{
    public const string Section = "time-measured";

    /// <summary>
    /// How far before its first launch a session's lines still count as its own, for a launch whose
    /// run does not say whether it was a fork. A run that records its fork needs no allowance.
    /// </summary>
    public static readonly TimeSpan LaunchTolerance = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(1);

    /// <summary>The run log is read again this often even when no card changed, so a launch logged after its card moved on is still seen.</summary>
    public static readonly TimeSpan RunsReadInterval = TimeSpan.FromMinutes(1);

    // Most of a measurement's optional values are absent, and a card can hold hundreds of sub-agents.
    private static readonly JsonSerializerOptions Stored = new(TheseusJson.Readable)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly ITranscriptFollower _follower;
    private readonly ICardDataStore _store;
    private readonly AgentTimeRules _rules;
    private readonly ISystemClock _clock;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, CardState> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<SessionState>> _bySession = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<SessionState> _queue = new();
    private readonly List<string> _failures = [];
    private readonly CancellationTokenSource _stopping = new();
    private Dictionary<string, Dictionary<string, DateTimeOffset?>> _sessionsByCard = new(StringComparer.OrdinalIgnoreCase);
    private string _signature = string.Empty;
    private DateTimeOffset _runsReadUtc = DateTimeOffset.MinValue;
    private Task _worker = Task.CompletedTask;
    private bool _working;
    private bool _disposed;

    public AgentTimeTracker(ITranscriptFollower follower, ICardDataStore store, AgentTimeRules rules, ISystemClock clock)
    {
        _follower = follower;
        _store = store;
        _rules = rules;
        _clock = clock;
    }

    private enum Phase
    {
        /// <summary>Waiting for, or in, a replay. Lines from the pump are held until it ends.</summary>
        Pending,

        Live,

        Settled,
    }

    public TimeSpan SilenceLimit => _rules.SilenceLimit;

    /// <summary>Completes when no replay is running and none is queued.</summary>
    public Task WhenIdleAsync()
    {
        lock (_gate)
        {
            return _worker;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task worker;

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            worker = _worker;
        }

        await _stopping.CancelAsync().ConfigureAwait(false);
        await worker.ConfigureAwait(false);
        _stopping.Dispose();
    }

    /// <summary>What went wrong in the background since the last call, each named once.</summary>
    public IReadOnlyList<string> TakeFailures()
    {
        lock (_gate)
        {
            string[] taken = [.. _failures];
            _failures.Clear();

            return taken;
        }
    }

    /// <summary>
    /// Brings the tracker in line with the board: loads what was measured for new cards, finds each
    /// card's sessions in the run log, queues the replays that are owed and saves what changed.
    /// </summary>
    /// <param name="runs">Read only when a card or its current session changed.</param>
    public async Task SyncAsync(
        IReadOnlyList<TrackedCard> cards, Func<IReadOnlyList<SessionRun>> runs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(runs);

        foreach (TrackedCard card in cards)
        {
            bool known;

            lock (_gate)
            {
                known = _cards.ContainsKey(card.Key);
            }

            if (!known)
            {
                CardMeasurement measurement = Normalised(card.Key,
                    await _store.ReadAsync<CardMeasurement>(card.Key, Section, cancellationToken).ConfigureAwait(false));

                lock (_gate)
                {
                    _cards.TryAdd(card.Key, new CardState(card.Key, measurement));
                }
            }
        }

        string signature = string.Join('\n', cards.Select(card => $"{card.Key}\t{card.CurrentSessionId}"));

        DateTimeOffset now = _clock.UtcNow;

        if (signature != _signature || now - _runsReadUtc >= RunsReadInterval)
        {
            _sessionsByCard = SessionsByCard(runs());
            _signature = signature;
            _runsReadUtc = now;
        }

        List<CardState> dirty = [];

        lock (_gate)
        {
            HashSet<string> wanted = new(cards.Select(card => card.Key), StringComparer.OrdinalIgnoreCase);

            foreach (string gone in _cards.Keys.Where(key => !wanted.Contains(key)).ToList())
            {
                Forget(_cards[gone]);
            }

            foreach (TrackedCard card in cards)
            {
                Reconcile(_cards[card.Key], card.CurrentSessionId, now);
            }

            dirty.AddRange(_cards.Values.Where(card => card.Dirty));
            StartWorker();
        }

        foreach (CardState card in dirty)
        {
            await SaveAsync(card, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The card's sources as measured so far, or null for a card the tracker has not been told of.</summary>
    /// <param name="toNow">Whether a running sub-agent's last stretch runs to <paramref name="nowUtc"/>; off, it ends at its last line.</param>
    public CardMeasureSnapshot? Snapshot(string cardKey, DateTimeOffset nowUtc, bool toNow)
    {
        lock (_gate)
        {
            if (!_cards.TryGetValue(cardKey, out CardState? card))
            {
                return null;
            }

            List<MeasuredSource> sources = [];

            foreach (SessionState session in card.Sessions.Values
                         .OrderBy(session => session.Measurement.Spans.FirstUtc ?? DateTimeOffset.MaxValue)
                         .ThenBy(session => session.Measurement.SessionId, StringComparer.Ordinal))
            {
                SessionMeasurement measured = session.Measurement;
                sources.Add(new MeasuredSource(measured.SessionId, null, null, null, string.Empty, true, "the session itself",
                    false, measured.Spans.FirstUtc, measured.Spans.LastUtc, measured.Spans.All(), [.. measured.Spans.Silences]));

                foreach (SubAgentMeasurement agent in measured.SubAgents.Values
                             .OrderBy(agent => agent.Spans.FirstUtc ?? DateTimeOffset.MaxValue)
                             .ThenBy(agent => agent.AgentId, StringComparer.Ordinal))
                {
                    bool running = !agent.Finished
                                   && agent.Spans.LastUtc is { } last
                                   && nowUtc - last <= _rules.SubAgentQuiet;

                    sources.Add(new MeasuredSource(measured.SessionId, agent.AgentId, agent.AgentType, agent.Description, agent.Group,
                        agent.Reason is not null, agent.Reason?.Describe() ?? AgentTimeRules.NotCountedReason,
                        running, agent.Spans.FirstUtc, agent.Spans.LastUtc,
                        agent.Spans.All(running && toNow ? nowUtc : null), [.. agent.Spans.Silences]));
                }
            }

            int unmeasured = card.Sessions.Values.Count(session => session.NeverMeasured);

            return new CardMeasureSnapshot(card.Key, unmeasured > 0, card.SessionsToMeasure,
                card.SessionsToMeasure - unmeasured, card.Sessions.Values.Sum(session => session.BytesRead), sources);
        }
    }

    public void OnLines(TranscriptSource source, IReadOnlyList<TranscriptLine> lines)
    {
        TimeLine[] converted = Convert(source, lines);

        lock (_gate)
        {
            foreach (SessionState session in StatesOf(source.SessionId))
            {
                if (session.Phase == Phase.Pending)
                {
                    session.Held.Add(new HeldEvent(source, converted, null, false));
                }
                else if (session.Phase == Phase.Live)
                {
                    Apply(session, source, converted);
                }
            }
        }
    }

    public void OnSubAgentMeta(TranscriptSource source, SubAgentMeta meta)
    {
        lock (_gate)
        {
            foreach (SessionState session in StatesOf(source.SessionId))
            {
                if (session.Phase == Phase.Pending)
                {
                    session.Held.Add(new HeldEvent(source, [], meta, false));
                }
                else if (session.Phase == Phase.Live)
                {
                    Apply(session, source, meta);
                }
            }
        }
    }

    public void OnRestarted(TranscriptSource source, TranscriptRestartReason reason)
    {
        lock (_gate)
        {
            foreach (SessionState session in StatesOf(source.SessionId))
            {
                if (session.Phase == Phase.Pending)
                {
                    session.Held.Add(new HeldEvent(source, [], null, true));
                }
                else if (session.Phase == Phase.Live)
                {
                    Restart(session, source);
                }
            }
        }
    }

    /// <exception cref="InvalidDataException">The card's measurement was written in another shape.</exception>
    private static CardMeasurement Normalised(string cardKey, CardMeasurement? read)
    {
        CardMeasurement measurement = new() { SchemaVersion = CardMeasurement.CurrentSchemaVersion };

        if (read is not null && read.SchemaVersion != CardMeasurement.CurrentSchemaVersion)
        {
            throw new InvalidDataException(
                $"The {Section} section of card {cardKey} has schemaVersion {read.SchemaVersion}; this build reads version {CardMeasurement.CurrentSchemaVersion}. Delete that section's file to measure the card again.");
        }

        if (read?.Sessions is not { } sessions)
        {
            return measurement;
        }

        foreach (SessionMeasurement session in sessions.Values)
        {
            session.SubAgents = session.SubAgents is { } agents
                ? new Dictionary<string, SubAgentMeasurement>(agents, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, SubAgentMeasurement>(StringComparer.OrdinalIgnoreCase);
            session.Spans ??= new MeasuredSpans();
            measurement.Sessions[session.SessionId] = session;
        }

        return measurement;
    }

    private static Dictionary<string, Dictionary<string, DateTimeOffset?>> SessionsByCard(IReadOnlyList<SessionRun> runs)
    {
        Dictionary<string, Dictionary<string, DateTimeOffset?>> byCard = new(StringComparer.OrdinalIgnoreCase);

        foreach (SessionRun run in runs.OrderBy(run => run.StartedUtc))
        {
            if (string.IsNullOrWhiteSpace(run.ClaudeSessionId) || string.IsNullOrWhiteSpace(run.WorkstreamKey))
            {
                continue;
            }

            if (!byCard.TryGetValue(run.WorkstreamKey, out Dictionary<string, DateTimeOffset?>? sessions))
            {
                sessions = new Dictionary<string, DateTimeOffset?>(StringComparer.OrdinalIgnoreCase);
                byCard[run.WorkstreamKey] = sessions;
            }

            // Only the first launch says where the session's own lines begin: a fork starts as a first
            // run over a transcript copied from its parent, and those copied lines are the parent's time.
            sessions.TryAdd(run.ClaudeSessionId, CountFrom(run));
        }

        return byCard;
    }

    /// <summary>
    /// Where a session's own lines begin. A run recorded as a fork inherited every line stamped
    /// before it started. A first run recorded without that fact may be a fork logged before forks
    /// were recorded, so its start is taken with an allowance.
    /// </summary>
    private static DateTimeOffset? CountFrom(SessionRun run)
    {
        if (run.LaunchMode != SessionLaunchMode.FirstRun)
        {
            return null;
        }

        return run.ForkedFromSessionId is null ? run.StartedUtc - LaunchTolerance : run.StartedUtc;
    }

    private void Reconcile(CardState card, string? currentSessionId, DateTimeOffset now)
    {
        Dictionary<string, DateTimeOffset?> sessions = new(
            _sessionsByCard.TryGetValue(card.Key, out Dictionary<string, DateTimeOffset?>? logged) ? logged : [],
            StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(currentSessionId))
        {
            sessions.TryAdd(currentSessionId, null);
        }

        // A session the card ran with no launch of its own in the run log stays the card's once it is no longer current.
        foreach (string known in card.Measurement.Sessions.Keys)
        {
            sessions.TryAdd(known, null);
        }

        foreach ((string sessionId, DateTimeOffset? countFrom) in sessions)
        {
            bool isCurrent = string.Equals(sessionId, currentSessionId, StringComparison.OrdinalIgnoreCase);

            if (!card.Sessions.TryGetValue(sessionId, out SessionState? session))
            {
                bool measuredBefore = card.Measurement.Sessions.TryGetValue(sessionId, out SessionMeasurement? measurement);
                measurement ??= new SessionMeasurement { SessionId = sessionId, CountFromUtc = countFrom };
                card.Measurement.Sessions[sessionId] = measurement;

                session = new SessionState(card, measurement)
                {
                    IsCurrent = isCurrent,
                    NeverMeasured = !measuredBefore,
                    Phase = measurement.Complete && !isCurrent ? Phase.Settled : Phase.Pending,
                };
                card.Sessions[sessionId] = session;

                if (session.NeverMeasured)
                {
                    card.SessionsToMeasure++;
                    card.Dirty = true;
                }

                if (!_bySession.TryGetValue(sessionId, out List<SessionState>? states))
                {
                    states = [];
                    _bySession[sessionId] = states;
                }

                states.Add(session);
            }
            else if (countFrom is not null && session.Measurement.CountFromUtc is null && !session.Queued)
            {
                // The launch was logged after the session was first seen: measure it again, this time
                // without the lines it inherited.
                session.Measurement.CountFromUtc = countFrom;
                session.Measurement.Spans = new MeasuredSpans();
                session.Measurement.Complete = false;
                session.IsCurrent = isCurrent;
                session.Phase = Phase.Pending;
                card.Dirty = true;
            }
            else if (session.IsCurrent != isCurrent)
            {
                // The pump follows a card's current session only, from offsets of its own, so a session
                // that starts or stops being current is measured to its end once more.
                session.IsCurrent = isCurrent;
                session.Phase = Phase.Pending;
                session.Measurement.Complete = false;
            }

            if (session.Phase == Phase.Pending && !session.Queued && session.RetryAfterUtc <= now)
            {
                session.Queued = true;
                _queue.Enqueue(session);
            }
        }
    }

    private void Forget(CardState card)
    {
        _cards.Remove(card.Key);

        foreach (SessionState session in card.Sessions.Values)
        {
            session.Forgotten = true;

            if (_bySession.TryGetValue(session.Measurement.SessionId, out List<SessionState>? states))
            {
                states.Remove(session);

                if (states.Count == 0)
                {
                    _bySession.Remove(session.Measurement.SessionId);
                }
            }
        }
    }

    private void StartWorker()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_working || _queue.Count == 0)
        {
            return;
        }

        _working = true;
        _worker = Task.Run(WorkAsync);
    }

    private async Task WorkAsync()
    {
        while (true)
        {
            SessionState session;

            lock (_gate)
            {
                if (_disposed || !_queue.TryDequeue(out session!))
                {
                    _working = false;

                    return;
                }
            }

            if (session.Forgotten)
            {
                continue;
            }

            try
            {
                await ReplayAsync(session, _stopping.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
            {
                lock (_gate)
                {
                    _working = false;
                }

                return;
            }
            catch (Exception exception)
            {
                TheseusLog.Error(exception, "Measuring the time of session {Session} on card {Card} failed",
                    session.Measurement.SessionId, session.Card.Key);

                lock (_gate)
                {
                    session.Queued = false;
                    session.RetryAfterUtc = _clock.UtcNow + RetryDelay;
                    _failures.Add(
                        $"The time of session {session.Measurement.SessionId} on card {session.Card.Key} could not be measured and will be tried again: {exception.Message}");
                }
            }
        }
    }

    private async Task ReplayAsync(SessionState session, CancellationToken cancellationToken)
    {
        await _follower.ReplayAsync(session.Measurement.SessionId, new ReplayObserver(this, session),
            new BytesRead(this, session), cancellationToken).ConfigureAwait(false);

        lock (_gate)
        {
            foreach (HeldEvent held in session.Held)
            {
                if (held.Restarted)
                {
                    Restart(session, held.Source);
                }
                else if (held.Meta is { } meta)
                {
                    Apply(session, held.Source, meta);
                }
                else
                {
                    Apply(session, held.Source, held.Lines);
                }
            }

            session.Held.Clear();
            session.Phase = session.IsCurrent ? Phase.Live : Phase.Settled;
            session.Measurement.Complete = !session.IsCurrent;
            session.NeverMeasured = false;
            session.Queued = false;
            session.Card.Dirty = true;
        }

        if (!session.Forgotten)
        {
            await SaveAsync(session.Card, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task SaveAsync(CardState card, CancellationToken cancellationToken)
    {
        await card.Saving.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            JsonNode? copy;

            lock (_gate)
            {
                if (!card.Dirty)
                {
                    return;
                }

                // Serialised under the gate: the store serialises on its own thread, and the lists
                // inside are appended to as lines arrive.
                copy = JsonSerializer.SerializeToNode(card.Measurement, Stored);
                card.Dirty = false;
            }

            try
            {
                await _store.WriteAsync(card.Key, Section, copy, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                lock (_gate)
                {
                    card.Dirty = true;
                }

                throw;
            }
        }
        finally
        {
            card.Saving.Release();
        }
    }

    private TimeLine[] Convert(TranscriptSource source, IReadOnlyList<TranscriptLine> lines)
    {
        TimeLine[] converted = new TimeLine[lines.Count];

        for (int index = 0; index < lines.Count; index++)
        {
            converted[index] = source.IsSubAgent ? TimeLine.OfSubAgent(lines[index], _rules) : TimeLine.OfSession(lines[index]);
        }

        return converted;
    }

    private IReadOnlyList<SessionState> StatesOf(string sessionId) =>
        _bySession.TryGetValue(sessionId, out List<SessionState>? states) ? states : [];

    private void Apply(SessionState session, TranscriptSource source, IReadOnlyList<TimeLine> lines)
    {
        bool changed = false;

        if (source.AgentId is { } agentId)
        {
            SubAgentMeasurement agent = AgentOf(session, source, agentId);

            foreach (TimeLine line in lines)
            {
                changed |= TranscriptMeasurer.Apply(agent, line, _rules.SilenceLimit);
            }
        }
        else
        {
            foreach (TimeLine line in lines)
            {
                changed |= TranscriptMeasurer.Apply(session.Measurement, line, _rules.SilenceLimit);
            }
        }

        session.Card.Dirty |= changed;
    }

    private static void Apply(SessionState session, TranscriptSource source, SubAgentMeta meta)
    {
        if (source.AgentId is not { } agentId)
        {
            return;
        }

        SubAgentMeasurement agent = AgentOf(session, source, agentId);

        if (agent.AgentType == meta.AgentType && agent.Description == meta.Description && agent.Finished == meta.Finished)
        {
            return;
        }

        agent.AgentType = meta.AgentType;
        agent.Description = meta.Description;
        agent.Finished = meta.Finished;
        session.Card.Dirty = true;
    }

    private static void Restart(SessionState session, TranscriptSource source)
    {
        if (source.AgentId is { } agentId)
        {
            SubAgentMeasurement agent = AgentOf(session, source, agentId);
            agent.Spans = new MeasuredSpans();
            agent.Reason = null;
        }
        else
        {
            session.Measurement.Spans = new MeasuredSpans();
        }

        session.Card.Dirty = true;
    }

    private static SubAgentMeasurement AgentOf(SessionState session, TranscriptSource source, string agentId)
    {
        if (!session.Measurement.SubAgents.TryGetValue(agentId, out SubAgentMeasurement? agent))
        {
            agent = new SubAgentMeasurement { AgentId = agentId, Group = GroupOf(source.Path) };
            session.Measurement.SubAgents[agentId] = agent;
            session.Card.Dirty = true;
        }

        return agent;
    }

    private static string GroupOf(string path)
    {
        string[] parts = (Path.GetDirectoryName(path) ?? string.Empty)
            .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        int root = Array.FindLastIndex(parts, part => string.Equals(part, "subagents", StringComparison.OrdinalIgnoreCase));

        return root < 0 ? string.Empty : string.Join('/', parts[(root + 1)..]);
    }

    private sealed record HeldEvent(TranscriptSource Source, IReadOnlyList<TimeLine> Lines, SubAgentMeta? Meta, bool Restarted);

    private sealed class CardState(string key, CardMeasurement measurement)
    {
        public string Key { get; } = key;

        public CardMeasurement Measurement { get; } = measurement;

        public Dictionary<string, SessionState> Sessions { get; } = new(StringComparer.OrdinalIgnoreCase);

        public SemaphoreSlim Saving { get; } = new(1, 1);

        public bool Dirty { get; set; }

        public int SessionsToMeasure { get; set; }
    }

    private sealed class SessionState(CardState card, SessionMeasurement measurement)
    {
        public CardState Card { get; } = card;

        public SessionMeasurement Measurement { get; } = measurement;

        public List<HeldEvent> Held { get; } = [];

        public Phase Phase { get; set; }

        public bool IsCurrent { get; set; }

        public bool NeverMeasured { get; set; }

        public bool Queued { get; set; }

        public bool Forgotten { get; set; }

        public DateTimeOffset RetryAfterUtc { get; set; } = DateTimeOffset.MinValue;

        public long BytesRead { get; set; }
    }

    private sealed class ReplayObserver(AgentTimeTracker tracker, SessionState session) : ITranscriptObserver
    {
        public void OnLines(TranscriptSource source, IReadOnlyList<TranscriptLine> lines)
        {
            TimeLine[] converted = tracker.Convert(source, lines);

            lock (tracker._gate)
            {
                tracker.Apply(session, source, converted);
            }
        }

        public void OnSubAgentMeta(TranscriptSource source, SubAgentMeta meta)
        {
            lock (tracker._gate)
            {
                Apply(session, source, meta);
            }
        }
    }

    private sealed class BytesRead(AgentTimeTracker tracker, SessionState session) : IProgress<long>
    {
        public void Report(long value)
        {
            lock (tracker._gate)
            {
                session.BytesRead = value;
            }
        }
    }
}
