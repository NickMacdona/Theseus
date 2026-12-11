using Theseus.Core.Abstractions;
using Theseus.Core.Cards;

namespace Theseus.Core.Liveness;

/// <summary>A card whose session is live, and whether the registry says it is working.</summary>
public sealed record LivenessCard(string Key, string Title, string SessionId, bool IsBusy);

public enum SubAgentState
{
    Running,
    Quiet,
    ProbablyDead,
    Finished,
}

/// <summary>Durations are awake time: the machine's sleep is never counted.</summary>
public sealed record SubAgentLiveness(
    string AgentId,
    string? AgentType,
    string? Description,
    SubAgentState State,
    TimeSpan SinceActivity,
    ToolActivity? LastTool,
    ToolActivity? OpenTool,
    TimeSpan? OpenFor)
{
    public string Label => AgentType is null && Description is null
        ? $"agent-{AgentId}"
        : Description is null ? AgentType! : $"{AgentType ?? "sub-agent"} \"{Description}\"";
}

/// <inheritdoc cref="SubAgentLiveness"/>
/// <param name="IsProbablyDead">Busy and silent for longer than <see cref="LivenessSettings.GoneAfter"/>; it is then quiet too.</param>
/// <param name="WaitingOnSubAgents">Busy, not quiet, and its latest activity is a running sub-agent's line, not its own.</param>
public sealed record CardLiveness(
    string CardKey,
    bool IsBusy,
    bool IsQuiet,
    bool IsProbablyDead,
    TimeSpan SinceActivity,
    ToolActivity? LastTool,
    ToolActivity? OpenTool,
    TimeSpan? OpenFor,
    IReadOnlyList<SubAgentLiveness> SubAgents,
    bool WaitingOnSubAgents)
{
    /// <summary>Running or quiet; a probably dead sub-agent is not counted.</summary>
    public int Running => SubAgents.Count(agent => agent.State is SubAgentState.Running or SubAgentState.Quiet);

    public int QuietSubAgents => SubAgents.Count(agent => agent.State == SubAgentState.Quiet);

    public int DeadSubAgents => SubAgents.Count(agent => agent.State == SubAgentState.ProbablyDead);

    public bool NeedsAttention => IsQuiet || QuietSubAgents > 0 || DeadSubAgents > 0;
}

public sealed record LivenessReport(IReadOnlyList<CardLiveness> Cards, IReadOnlyList<string> Notices);

/// <summary>
/// Applies the quiet and gone rules to every card with a live session, using the tracker's facts
/// and the sleep log, and tells the owner, once per quiet spell, when a session or sub-agent goes quiet.
///
/// Quiet: a session whose registry status is busy, or a sub-agent that has not finished, whose
/// reference instant lies more than a threshold of awake time ago. The reference is the time of its
/// latest transcript line (for a session, the latest line of its own transcript or of any of its
/// sub-agents that has not finished), or the moment the board began watching it when it has written none since. The
/// threshold is <see cref="LivenessSettings.QuietDuringToolCall"/> while it has a tool call open,
/// and <see cref="LivenessSettings.QuietBetweenToolCalls"/> otherwise.
///
/// Gone: a session whose registry status is busy, or an unfinished sub-agent, whose reference lies
/// more than <see cref="LivenessSettings.GoneAfter"/> of awake time ago, whatever is open. It is the
/// same spell as the quiet one it grew out of, so the owner is told of it once, in whichever words
/// apply when the spell is first seen.
///
/// A spell is identified by its reference instant: it ends when a new line moves the reference,
/// and the next spell is told about afresh.
/// </summary>
public sealed class LivenessBoard
{
    public const string LogKind = "liveness";

    private readonly ActivityTracker _tracker;
    private readonly ISleepLog _sleep;
    private readonly ICardDataStore _data;
    private readonly ICardLog _log;
    private readonly ISystemClock _clock;
    private readonly LivenessSettings _settings;
    private readonly Dictionary<string, LivenessCardData> _marks = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _restored = new(StringComparer.OrdinalIgnoreCase);

    public LivenessBoard(
        ActivityTracker tracker, ISleepLog sleep, ICardDataStore data, ICardLog log, ISystemClock clock, LivenessSettings settings)
    {
        _tracker = tracker;
        _sleep = sleep;
        _data = data;
        _log = log;
        _clock = clock;
        _settings = settings;
    }

    /// <param name="cards">The cards whose session is live.</param>
    /// <param name="watched">Every session the board follows; the tracker forgets the rest.</param>
    /// <remarks>Calls do not overlap: the refresh pipeline runs one gather of a participant at a time.</remarks>
    public async Task<LivenessReport> EvaluateAsync(
        IReadOnlyList<LivenessCard> cards, IReadOnlySet<string> watched, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(watched);

        _tracker.Retain(watched);

        List<CardLiveness> results = [];
        List<string> notices = [];

        foreach (LivenessCard card in cards)
        {
            await RestoreAsync(card, cancellationToken).ConfigureAwait(false);
            _tracker.Watch(card.SessionId);

            SessionActivitySnapshot snapshot = _tracker.Snapshot(card.SessionId, _settings.GoneAfter)!;
            CardLiveness liveness = await JudgeAsync(card, snapshot, cancellationToken).ConfigureAwait(false);

            results.Add(liveness);
            await TellAsync(card, snapshot, liveness, notices, cancellationToken).ConfigureAwait(false);
        }

        return new LivenessReport(results, notices);
    }

    private async Task<CardLiveness> JudgeAsync(LivenessCard card, SessionActivitySnapshot snapshot, CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.UtcNow;
        TimeSpan since = await AwakeSinceAsync(snapshot.ReferenceUtc, now, cancellationToken).ConfigureAwait(false);
        ToolActivity? open = snapshot.Facts.OpenTool;
        TimeSpan? openFor = open is null ? null : await AwakeSinceAsync(open.StartedUtc, now, cancellationToken).ConfigureAwait(false);
        bool quiet = card.IsBusy && since > Threshold(open);
        bool dead = card.IsBusy && since > _settings.GoneAfter;

        List<SubAgentLiveness> agents = [];

        foreach (SubAgentActivity agent in snapshot.SubAgents)
        {
            TimeSpan agentSince = await AwakeSinceAsync(agent.Facts.ReferenceUtc, now, cancellationToken).ConfigureAwait(false);
            ToolActivity? agentOpen = agent.Finished ? null : agent.Facts.OpenTool;
            TimeSpan? agentOpenFor = agentOpen is null
                ? null
                : await AwakeSinceAsync(agentOpen.StartedUtc, now, cancellationToken).ConfigureAwait(false);
            SubAgentState state = agent.Finished ? SubAgentState.Finished
                : agentSince > _settings.GoneAfter ? SubAgentState.ProbablyDead
                : agentSince > Threshold(agentOpen) ? SubAgentState.Quiet
                : SubAgentState.Running;

            agents.Add(new SubAgentLiveness(agent.AgentId, agent.AgentType, agent.Description, state, agentSince,
                agent.Facts.LastTool, agentOpen, agentOpenFor));
        }

        List<SubAgentLiveness> ordered =
        [
            .. agents.Where(agent => agent.State != SubAgentState.Finished).OrderBy(agent => agent.SinceActivity).ThenBy(agent => agent.AgentId),
            .. agents.Where(agent => agent.State == SubAgentState.Finished).OrderBy(agent => agent.SinceActivity).ThenBy(agent => agent.AgentId),
        ];

        return new CardLiveness(card.Key, card.IsBusy, quiet, dead, since, snapshot.Facts.LastTool, open, openFor, ordered,
            card.IsBusy && !quiet && snapshot.KeptBySubAgents);
    }

    private async Task TellAsync(
        LivenessCard card, SessionActivitySnapshot snapshot, CardLiveness liveness, List<string> notices, CancellationToken cancellationToken)
    {
        if (liveness.IsQuiet && snapshot.Facts.NotifiedQuietSinceUtc != snapshot.ReferenceUtc)
        {
            string state = liveness.IsProbablyDead
                ? $"has written nothing for {LivenessText.Duration(liveness.SinceActivity)} while working and is probably dead"
                : $"quiet for {LivenessText.Duration(liveness.SinceActivity)} while working";
            string text = $"{card.Title}: {state}; {Doing(liveness.OpenTool, liveness.OpenFor, liveness.LastTool)}.";

            await RecordAsync(card, new QuietSpellMark(card.SessionId, null, snapshot.ReferenceUtc, null, null, liveness.LastTool?.Name),
                text, cancellationToken).ConfigureAwait(false);
            notices.Add(text);
        }

        foreach (SubAgentLiveness agent in liveness.SubAgents.Where(agent => agent.State is SubAgentState.Quiet or SubAgentState.ProbablyDead))
        {
            SubAgentActivity facts = snapshot.SubAgents.First(known => known.AgentId == agent.AgentId);

            if (facts.Facts.NotifiedQuietSinceUtc == facts.Facts.ReferenceUtc)
            {
                continue;
            }

            string state = agent.State == SubAgentState.ProbablyDead
                ? $"has written nothing for {LivenessText.Duration(agent.SinceActivity)} and is probably dead"
                : $"quiet for {LivenessText.Duration(agent.SinceActivity)}";
            string text = $"{card.Title}: sub-agent {agent.Label} {state}; {Doing(agent.OpenTool, agent.OpenFor, agent.LastTool)}.";

            await RecordAsync(card, new QuietSpellMark(card.SessionId, agent.AgentId, facts.Facts.ReferenceUtc, agent.AgentType,
                agent.Description, agent.LastTool?.Name), text, cancellationToken).ConfigureAwait(false);
            notices.Add(text);
        }
    }

    private async Task RecordAsync(LivenessCard card, QuietSpellMark mark, string text, CancellationToken cancellationToken)
    {
        LivenessCardData data = (_marks.GetValueOrDefault(card.Key) ?? new LivenessCardData([])).With(mark);

        await _data.WriteAsync(card.Key, LivenessCardData.Section, data, cancellationToken).ConfigureAwait(false);
        await _log.AppendAsync(card.Key, new CardLogEntry(_clock.UtcNow, LogKind, text, null, mark.AgentId ?? mark.SessionId),
            cancellationToken).ConfigureAwait(false);

        _marks[card.Key] = data;
        _tracker.MarkNotified(mark.SessionId, mark.AgentId, mark.SinceUtc);
    }

    private async Task RestoreAsync(LivenessCard card, CancellationToken cancellationToken)
    {
        if (_restored.Contains(card.Key + "|" + card.SessionId))
        {
            return;
        }

        if (!_marks.TryGetValue(card.Key, out LivenessCardData? data))
        {
            data = await _data.ReadAsync<LivenessCardData>(card.Key, LivenessCardData.Section, cancellationToken).ConfigureAwait(false)
                   ?? new LivenessCardData([]);
            _marks[card.Key] = data;
        }

        foreach (QuietSpellMark mark in data.Spells.Where(spell =>
                     string.Equals(spell.SessionId, card.SessionId, StringComparison.OrdinalIgnoreCase)))
        {
            _tracker.Restore(mark);
        }

        _restored.Add(card.Key + "|" + card.SessionId);
    }

    private TimeSpan Threshold(ToolActivity? open) =>
        open is null ? _settings.QuietBetweenToolCalls : _settings.QuietDuringToolCall;

    private Task<TimeSpan> AwakeSinceAsync(DateTimeOffset fromUtc, DateTimeOffset now, CancellationToken cancellationToken) =>
        _sleep.AwakeBetweenAsync(fromUtc, now, cancellationToken);

    public static string Doing(ToolActivity? open, TimeSpan? openFor, ToolActivity? last) =>
        open is not null ? $"{open.Name} has been running for {LivenessText.Duration(openFor ?? TimeSpan.Zero)}"
        : last is not null ? $"its last tool call was {last.Name}"
        : "it has made no tool call yet";
}
