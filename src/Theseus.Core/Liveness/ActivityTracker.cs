using Theseus.Core.Transcripts;

namespace Theseus.Core.Liveness;

/// <summary>
/// Keeps, per followed session and per sub-agent, only the latest facts: when it last wrote a line,
/// its last tool call and which calls are still open. Constant work per line. Re-delivered lines
/// change nothing: times only move forward, and a call is opened and closed by its tool-use id,
/// with recently closed ids remembered so a replayed call is not opened again.
/// </summary>
public sealed class ActivityTracker : ITranscriptObserver
{
    private const int MaxOpenCalls = 32;
    private const int RememberedClosedCalls = 256;

    private readonly Func<DateTimeOffset> _now;
    private readonly TimeSpan _retention;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, SessionState> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public ActivityTracker(Func<DateTimeOffset> now, LivenessSettings settings)
    {
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(settings);

        _now = now;
        _retention = settings.SubAgentRetention;
    }

    public void OnLines(TranscriptSource source, IReadOnlyList<TranscriptLine> lines)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(lines);

        DateTimeOffset now = _now();

        lock (_gate)
        {
            Subject subject = SubjectOf(source, now);

            foreach (TranscriptLine line in lines)
            {
                subject.Apply(line, line.TimestampUtc ?? now);
            }
        }
    }

    public void OnSubAgentMeta(TranscriptSource source, SubAgentMeta meta)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(meta);

        DateTimeOffset now = _now();

        lock (_gate)
        {
            AgentState agent = Session(source.SessionId, now).Agent(meta.AgentId, now);
            agent.AgentType = meta.AgentType ?? agent.AgentType;
            agent.Description = meta.Description ?? agent.Description;

            if (meta.Finished && !agent.Finished)
            {
                agent.Finished = true;
                agent.FinishedUtc = now;
                agent.Open.Clear();
            }
        }
    }

    /// <summary>Starts the clock for a session the board watches, if it has not been heard of yet.</summary>
    public void Watch(string sessionId)
    {
        lock (_gate)
        {
            Session(sessionId, _now());
        }
    }

    /// <summary>Forgets every session not in the set: a card moved on to another session, or was removed.</summary>
    public void Retain(IReadOnlySet<string> sessionIds)
    {
        ArgumentNullException.ThrowIfNull(sessionIds);

        lock (_gate)
        {
            foreach (string gone in _sessions.Keys.Where(id => !sessionIds.Contains(id)).ToList())
            {
                _sessions.Remove(gone);
            }
        }
    }

    /// <summary>
    /// The session's facts, after dropping sub-agents that finished, or stopped writing, more than
    /// the retention period (plus <paramref name="goneAfter"/> for one that never finished) ago.
    /// </summary>
    public SessionActivitySnapshot? Snapshot(string sessionId, TimeSpan goneAfter)
    {
        DateTimeOffset now = _now();

        lock (_gate)
        {
            if (!_sessions.TryGetValue(sessionId, out SessionState? session))
            {
                return null;
            }

            foreach ((string id, AgentState agent) in session.Agents.ToList())
            {
                bool expired = agent.Finished
                    ? now - agent.FinishedUtc!.Value > _retention
                    : now - agent.Reference > goneAfter + _retention;

                if (expired)
                {
                    session.Agents.Remove(id);
                }
            }

            return new SessionActivitySnapshot(sessionId, session.Facts(),
            [
                .. session.Agents.Values.Select(agent =>
                    new SubAgentActivity(agent.Id, agent.AgentType, agent.Description, agent.Finished, agent.FinishedUtc, agent.Facts())),
            ]);
        }
    }

    /// <summary>Records that the owner was told about the quiet spell that began at <paramref name="sinceUtc"/>.</summary>
    public void MarkNotified(string sessionId, string? agentId, DateTimeOffset sinceUtc)
    {
        lock (_gate)
        {
            if (_sessions.TryGetValue(sessionId, out SessionState? session)
                && (agentId is null ? session : (Subject?)session.Agents.GetValueOrDefault(agentId)) is { } subject)
            {
                subject.NotifiedSince = sinceUtc;
            }
        }
    }

    /// <summary>
    /// Restores a quiet spell the owner was told about before the board restarted. A subject the
    /// tracker has heard nothing new from is taken to have been quiet since then; one that has
    /// written since keeps what it wrote.
    /// </summary>
    public void Restore(QuietSpellMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);

        DateTimeOffset now = _now();

        lock (_gate)
        {
            SessionState session = Session(mark.SessionId, now);
            Subject subject = mark.AgentId is null ? session : session.Agent(mark.AgentId, now);

            if (subject is AgentState agent)
            {
                agent.AgentType ??= mark.AgentType;
                agent.Description ??= mark.Description;
            }

            if (subject.LastLine is null || subject.LastLine <= mark.SinceUtc)
            {
                subject.LastLine = mark.SinceUtc;
                subject.NotifiedSince = mark.SinceUtc;

                if (subject.LastTool is null && mark.LastTool is { } tool)
                {
                    subject.LastTool = new ToolActivity(tool, mark.SinceUtc);
                }
            }
        }
    }

    private Subject SubjectOf(TranscriptSource source, DateTimeOffset now)
    {
        SessionState session = Session(source.SessionId, now);

        return source.AgentId is { } agentId ? session.Agent(agentId, now) : session;
    }

    private SessionState Session(string sessionId, DateTimeOffset now)
    {
        if (!_sessions.TryGetValue(sessionId, out SessionState? session))
        {
            session = new SessionState(now);
            _sessions[sessionId] = session;
        }

        return session;
    }

    private abstract class Subject(DateTimeOffset watchedSince)
    {
        private readonly HashSet<string> _closed = new(StringComparer.Ordinal);
        private readonly Queue<string> _closedOrder = new();

        public DateTimeOffset WatchedSince { get; } = watchedSince;

        public DateTimeOffset? LastLine { get; set; }

        public ToolActivity? LastTool { get; set; }

        public Dictionary<string, ToolActivity> Open { get; } = new(StringComparer.Ordinal);

        public DateTimeOffset? NotifiedSince { get; set; }

        public DateTimeOffset Reference => LastLine ?? WatchedSince;

        public void Apply(TranscriptLine line, DateTimeOffset at)
        {
            if (LastLine is null || at > LastLine)
            {
                LastLine = at;
            }

            foreach (ToolCall call in line.ToolCalls)
            {
                ToolActivity started = new(call.Name, at);

                if (LastTool is null || started.StartedUtc >= LastTool.StartedUtc)
                {
                    LastTool = started;
                }

                if (!_closed.Contains(call.Id) && Open.Count < MaxOpenCalls)
                {
                    Open.TryAdd(call.Id, started);
                }
            }

            foreach (ToolResult result in line.ToolResults)
            {
                Open.Remove(result.ToolUseId);
                Close(result.ToolUseId);
            }

            if (line.TurnDurationMs is not null)
            {
                foreach (string id in Open.Keys.ToList())
                {
                    Open.Remove(id);
                    Close(id);
                }
            }
        }

        public ActivityFacts Facts() => new(
            WatchedSince,
            LastLine,
            LastTool,
            Open.Values.OrderBy(call => call.StartedUtc).FirstOrDefault(),
            NotifiedSince);

        private void Close(string id)
        {
            if (!_closed.Add(id))
            {
                return;
            }

            _closedOrder.Enqueue(id);

            if (_closedOrder.Count > RememberedClosedCalls)
            {
                _closed.Remove(_closedOrder.Dequeue());
            }
        }
    }

    private sealed class SessionState(DateTimeOffset watchedSince) : Subject(watchedSince)
    {
        public Dictionary<string, AgentState> Agents { get; } = new(StringComparer.OrdinalIgnoreCase);

        public AgentState Agent(string agentId, DateTimeOffset now)
        {
            if (!Agents.TryGetValue(agentId, out AgentState? agent))
            {
                agent = new AgentState(agentId, now);
                Agents[agentId] = agent;
            }

            return agent;
        }
    }

    private sealed class AgentState(string id, DateTimeOffset watchedSince) : Subject(watchedSince)
    {
        public string Id { get; } = id;

        public string? AgentType { get; set; }

        public string? Description { get; set; }

        public bool Finished { get; set; }

        public DateTimeOffset? FinishedUtc { get; set; }
    }
}
