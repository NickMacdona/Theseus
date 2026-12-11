using Theseus.Core.Abstractions;
using Theseus.Core.Domain;
using Theseus.Core.Liveness;

namespace Theseus.Core.AgentTime;

/// <summary>One source's time on a card, with sleep taken out, and the silences left out of it.</summary>
public sealed record SourceFigure(MeasuredSource Source, double Seconds, IReadOnlyList<ExcludedSilence> Excluded)
{
    public double ExcludedSeconds => Excluded.Sum(silence => silence.Seconds);
}

/// <summary>
/// A card's two figures. Agent time is every session in full plus every counted sub-agent in
/// full; attended time is what the board sampled at the card's terminal. They are never added.
/// </summary>
/// <param name="Silences">Every excluded silence of every source, counted or not, oldest first; none of it is in any figure.</param>
/// <param name="SilenceLimit">The limit a silence's awake time had to pass to be excluded.</param>
public sealed record CardTimeFigures(
    string CardKey,
    bool Measuring,
    string Progress,
    double AgentTodaySeconds,
    double AgentTotalSeconds,
    double AttendedTodaySeconds,
    double AttendedTotalSeconds,
    IReadOnlyList<ExcludedSilence> Silences,
    double ExcludedTodaySeconds,
    TimeSpan SilenceLimit,
    CardTimeData Data,
    IReadOnlyList<SourceFigure> Sources)
{
    public double ExcludedTotalSeconds => Silences.Sum(silence => silence.Seconds);

    public double? EstimateSeconds => Data.EstimateHours is { } hours ? hours * 3600 : null;

    /// <summary>Estimate less actual: negative once the card is over its estimate. Null without an estimate.</summary>
    public double? RemainingSeconds => EstimateSeconds is { } estimate ? estimate - AgentTotalSeconds : null;

    public bool OverEstimate => RemainingSeconds < 0;
}

/// <summary>One source's seconds within one ticket and local day, and the awake seconds of its silences excluded there.</summary>
/// <param name="ExcludedSilences">The excluded silences with awake time in this cell; one that crosses midnight is counted on each day.</param>
public sealed record SourceShare(string CardKey, MeasuredSource Source, double Seconds, double ExcludedSeconds, int ExcludedSilences);

/// <param name="Ticket">Null is time on cards with no ticket.</param>
/// <param name="AgentSeconds">The sessions and the counted sub-agents; not the sub-agents that only read. Never any excluded silence.</param>
/// <param name="ExcludedSeconds">The awake seconds of every source's excluded silences in this cell, counted or not; for information.</param>
/// <param name="Shares">Every source with time or an excluded silence in this cell, counted or not.</param>
public sealed record TicketDay(
    string? Ticket,
    DateOnly Day,
    double AgentSeconds,
    double AttendedSeconds,
    double ExcludedSeconds,
    int ExcludedSilences,
    IReadOnlyList<SourceShare> Shares);

/// <summary>
/// A silence between two consecutive lines of one source whose awake time passed the limit, so none
/// of it counts. For a session it is a piece of such a silence that none of its sub-agents was active in.
/// </summary>
/// <param name="Awake">The silence less the sleep recorded in it.</param>
public sealed record ExcludedSilence(MeasuredSource Source, UtcSpan Span, IReadOnlyList<UtcSpan> Awake)
{
    public double Seconds => TimeArithmetic.Seconds(Awake);
}

/// <summary>A source's counted stretches and its excluded silences, once sleep is known.</summary>
public sealed record SourceTime(IReadOnlyList<UtcSpan> Counted, IReadOnlyList<ExcludedSilence> Excluded);

public static class SilenceRule
{
    /// <summary>
    /// Takes sleep out of each of a card's sources, in the order given. A session's silence is
    /// judged against the session together with its own sub-agents: the part of it during which
    /// one of them was inside a measured stretch counts like any other time between two lines.
    /// What is left is cut into pieces, and a piece whose awake time is longer than the limit is
    /// excluded on its own; a shorter one, sleep or not, counts. A sub-agent's silence is judged
    /// on its own lines only.
    /// </summary>
    /// <param name="sleeps">Ordered by start.</param>
    public static IReadOnlyList<SourceTime> Apply(IReadOnlyList<MeasuredSource> sources, IReadOnlyList<UtcSpan> sleeps, TimeSpan limit)
    {
        ArgumentNullException.ThrowIfNull(sources);

        return [.. sources.Select(source => Apply(source, sleeps, limit, source.IsSubAgent ? [] : SubAgentStretches(source, sources)))];
    }

    private static SourceTime Apply(MeasuredSource source, IReadOnlyList<UtcSpan> sleeps, TimeSpan limit, IReadOnlyList<UtcSpan> active)
    {
        List<UtcSpan> counted = [.. TimeArithmetic.Awake(source.Spans, sleeps)];
        List<ExcludedSilence> excluded = [];

        void Judge(UtcSpan piece)
        {
            List<UtcSpan> awake = [.. TimeArithmetic.Awake(piece, sleeps)];

            if (TimeArithmetic.Seconds(awake) > limit.TotalSeconds)
            {
                excluded.Add(new ExcludedSilence(source, piece, awake));
            }
            else
            {
                counted.AddRange(awake);
            }
        }

        foreach (UtcSpan silence in source.Silences)
        {
            DateTimeOffset cursor = silence.Start;

            foreach (UtcSpan stretch in active)
            {
                if (stretch.End <= cursor)
                {
                    continue;
                }

                if (stretch.Start >= silence.End)
                {
                    break;
                }

                if (stretch.Start > cursor)
                {
                    Judge(new UtcSpan(cursor, stretch.Start));
                    cursor = stretch.Start;
                }

                DateTimeOffset coveredEnd = stretch.End < silence.End ? stretch.End : silence.End;
                counted.AddRange(TimeArithmetic.Awake(new UtcSpan(cursor, coveredEnd), sleeps));
                cursor = coveredEnd;
            }

            if (cursor < silence.End)
            {
                Judge(new UtcSpan(cursor, silence.End));
            }
        }

        return new SourceTime(counted, excluded);
    }

    private static List<UtcSpan> SubAgentStretches(MeasuredSource session, IReadOnlyList<MeasuredSource> sources)
    {
        List<UtcSpan> merged = [];

        foreach (UtcSpan stretch in sources
                     .Where(source => source.IsSubAgent && string.Equals(source.SessionId, session.SessionId, StringComparison.OrdinalIgnoreCase))
                     .SelectMany(source => source.Spans)
                     .OrderBy(stretch => stretch.Start))
        {
            if (merged.Count > 0 && stretch.Start <= merged[^1].End)
            {
                if (stretch.End > merged[^1].End)
                {
                    merged[^1] = merged[^1] with { End = stretch.End };
                }
            }
            else
            {
                merged.Add(stretch);
            }
        }

        return merged;
    }
}

/// <summary>The Time feature's logic, with nothing of the window in it.</summary>
public sealed class AgentTimeService
{
    private readonly AgentTimeTracker _tracker;
    private readonly CardTimeStore _cards;
    private readonly AttendedTimeReader _attended;
    private readonly ISleepLog _sleep;
    private readonly IRunLog _runs;
    private readonly ISystemClock _clock;
    private readonly TimeZoneInfo _zone;
    private volatile IReadOnlyList<string> _known = [];

    public AgentTimeService(
        AgentTimeTracker tracker,
        CardTimeStore cards,
        AttendedTimeReader attended,
        ISleepLog sleep,
        IRunLog runs,
        ISystemClock clock,
        TimeZoneInfo zone)
    {
        _tracker = tracker;
        _cards = cards;
        _attended = attended;
        _sleep = sleep;
        _runs = runs;
        _clock = clock;
        _zone = zone;
    }

    public TimeZoneInfo Zone => _zone;

    public DateOnly Today => TimeArithmetic.LocalDay(_clock.UtcNow, _zone);

    public IReadOnlyList<string> TakeFailures() => _tracker.TakeFailures();

    /// <summary>Brings the measuring up to date with the board and returns every card's figures.</summary>
    public async Task<IReadOnlyList<CardTimeFigures>> RefreshAsync(IReadOnlyList<Workstream> cards, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cards);

        await _tracker.SyncAsync([.. cards.Select(card => new TrackedCard(card.Key, card.LastSessionId))], _runs.Read,
            cancellationToken).ConfigureAwait(false);
        await _attended.RefreshAsync(cancellationToken).ConfigureAwait(false);

        IReadOnlyList<UtcSpan> sleeps = await SleepsAsync(cancellationToken).ConfigureAwait(false);
        DateTimeOffset now = _clock.UtcNow;
        List<CardTimeFigures> figures = [];

        foreach (Workstream card in cards)
        {
            CardTimeData data = await _cards.ObserveCardAsync(card.Key, card.JiraKeys.FirstOrDefault(), now, cancellationToken)
                .ConfigureAwait(false);

            if (_tracker.Snapshot(card.Key, now, toNow: true) is { } snapshot)
            {
                figures.Add(Figures(snapshot, data, sleeps, now));
            }
        }

        _known = [.. cards.Select(card => card.Key)];

        return figures;
    }

    /// <summary>The figures of one card as they stand, without reading any transcript.</summary>
    public async Task<CardTimeFigures?> FiguresAsync(string cardKey, CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.UtcNow;

        if (_tracker.Snapshot(cardKey, now, toNow: true) is not { } snapshot)
        {
            return null;
        }

        return Figures(snapshot, await _cards.ReadAsync(cardKey, cancellationToken).ConfigureAwait(false),
            await SleepsAsync(cancellationToken).ConfigureAwait(false), now);
    }

    /// <exception cref="InvalidDataException">The sleep record has a line that cannot be read; the message names the file.</exception>
    private async Task<IReadOnlyList<UtcSpan>> SleepsAsync(CancellationToken cancellationToken) =>
    [
        .. (await _sleep.OverlappingAsync(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, cancellationToken).ConfigureAwait(false))
            .Select(sleep => new UtcSpan(sleep.StartUtc, sleep.EndUtc)),
    ];

    public Task SetEstimateAsync(string cardKey, double? hours, CancellationToken cancellationToken) =>
        _cards.SetEstimateAsync(cardKey, hours, cancellationToken);

    /// <summary>Puts the card's time on this ticket from now on, or with null back on the card's first issue key.</summary>
    public Task SetTicketAsync(string cardKey, string? ticket, string? cardFirstIssueKey, CancellationToken cancellationToken) =>
        _cards.SetOwnerTicketAsync(cardKey, ticket, cardFirstIssueKey, _clock.UtcNow, cancellationToken);

    /// <summary>
    /// Both figures per ticket per local day, for the cards of the last refresh, newest day first.
    /// </summary>
    /// <param name="toNow">Whether a running sub-agent is timed up to now; an export leaves it at its last line.</param>
    public async Task<IReadOnlyList<TicketDay>> TableAsync(DateOnly from, DateOnly to, bool toNow, CancellationToken cancellationToken)
    {
        IReadOnlyList<UtcSpan> sleeps = await SleepsAsync(cancellationToken).ConfigureAwait(false);
        DateTimeOffset now = _clock.UtcNow;
        Dictionary<(string Ticket, DateOnly Day), Cell> cells = [];

        Cell CellFor(string? ticket, DateOnly day)
        {
            (string, DateOnly) key = (ticket?.ToUpperInvariant() ?? string.Empty, day);

            if (!cells.TryGetValue(key, out Cell? cell))
            {
                cell = new Cell(ticket, day);
                cells[key] = cell;
            }

            return cell;
        }

        foreach (string cardKey in _known)
        {
            if (_tracker.Snapshot(cardKey, now, toNow) is not { } snapshot)
            {
                continue;
            }

            CardTimeData data = await _cards.ReadAsync(cardKey, cancellationToken).ConfigureAwait(false);

            IReadOnlyList<SourceTime> times = SilenceRule.Apply(snapshot.Sources, sleeps, _tracker.SilenceLimit);

            for (int index = 0; index < snapshot.Sources.Count; index++)
            {
                MeasuredSource source = snapshot.Sources[index];
                SourceTime time = times[index];

                foreach ((string? ticket, DateOnly day, double seconds) in Split(time.Counted, data, from, to))
                {
                    CellFor(ticket, day).Add(cardKey, source, seconds, 0, 0);
                }

                foreach (ExcludedSilence silence in time.Excluded)
                {
                    foreach (IGrouping<(string? Ticket, DateOnly Day), double> piece in Split(silence.Awake, data, from, to)
                                 .GroupBy(piece => (piece.Ticket, piece.Day), piece => piece.Seconds))
                    {
                        CellFor(piece.Key.Ticket, piece.Key.Day).Add(cardKey, source, 0, piece.Sum(), 1);
                    }
                }
            }

            foreach ((string? ticket, DateOnly day, double seconds) in Split(_attended.For(cardKey), data, from, to))
            {
                CellFor(ticket, day).Attended += seconds;
            }
        }

        return
        [
            .. cells.Values
                .OrderByDescending(cell => cell.Day)
                .ThenBy(cell => cell.Ticket ?? "￿", StringComparer.OrdinalIgnoreCase)
                .Select(cell => cell.ToTicketDay()),
        ];
    }

    private IEnumerable<(string? Ticket, DateOnly Day, double Seconds)> Split(
        IEnumerable<UtcSpan> spans, CardTimeData data, DateOnly from, DateOnly to)
    {
        foreach (UtcSpan span in spans)
        {
            foreach ((string? ticket, UtcSpan byTicket) in TimeArithmetic.ByTicket(span, data))
            {
                foreach ((DateOnly day, UtcSpan byDay) in TimeArithmetic.ByLocalDay(byTicket, _zone))
                {
                    if (day >= from && day <= to && byDay.Seconds > 0)
                    {
                        yield return (ticket, day, byDay.Seconds);
                    }
                }
            }
        }
    }

    private CardTimeFigures Figures(CardMeasureSnapshot snapshot, CardTimeData data, IReadOnlyList<UtcSpan> sleeps, DateTimeOffset now)
    {
        DateOnly today = TimeArithmetic.LocalDay(now, _zone);
        List<SourceFigure> sources = [];
        List<ExcludedSilence> silences = [];
        double total = 0;
        double todaySeconds = 0;
        double excludedToday = 0;

        IReadOnlyList<SourceTime> times = SilenceRule.Apply(snapshot.Sources, sleeps, _tracker.SilenceLimit);

        for (int index = 0; index < snapshot.Sources.Count; index++)
        {
            MeasuredSource source = snapshot.Sources[index];
            SourceTime time = times[index];
            double seconds = TimeArithmetic.Seconds(time.Counted);
            sources.Add(new SourceFigure(source, seconds, time.Excluded));
            silences.AddRange(time.Excluded);
            excludedToday += time.Excluded.Sum(silence => TimeArithmetic.SecondsOn(silence.Awake, today, _zone));

            if (source.Counted)
            {
                total += seconds;
                todaySeconds += TimeArithmetic.SecondsOn(time.Counted, today, _zone);
            }
        }

        IReadOnlyList<UtcSpan> attended = _attended.For(snapshot.CardKey);
        string progress = snapshot.Measuring
            ? $"measuring: {snapshot.SessionsMeasured} of {snapshot.SessionsToMeasure} session(s), {snapshot.BytesRead / (1024.0 * 1024.0):0.0} MB read"
            : string.Empty;

        return new CardTimeFigures(snapshot.CardKey, snapshot.Measuring, progress, todaySeconds, total,
            TimeArithmetic.SecondsOn(attended, today, _zone), TimeArithmetic.Seconds(attended),
            [.. silences.OrderBy(silence => silence.Span.Start)], excludedToday, _tracker.SilenceLimit, data, sources);
    }

    private sealed class Cell(string? ticket, DateOnly day)
    {
        private readonly Dictionary<(string Card, string Session, string? Agent), SourceShare> _shares = [];

        public string? Ticket { get; } = ticket;

        public DateOnly Day { get; } = day;

        public double Attended { get; set; }

        public void Add(string cardKey, MeasuredSource source, double seconds, double excludedSeconds, int excludedSilences)
        {
            (string, string, string?) key = (cardKey, source.SessionId, source.AgentId);
            SourceShare had = _shares.TryGetValue(key, out SourceShare? existing) ? existing : new SourceShare(cardKey, source, 0, 0, 0);

            _shares[key] = had with
            {
                Seconds = had.Seconds + seconds,
                ExcludedSeconds = had.ExcludedSeconds + excludedSeconds,
                ExcludedSilences = had.ExcludedSilences + excludedSilences,
            };
        }

        public TicketDay ToTicketDay()
        {
            List<SourceShare> shares = [.. _shares.Values];

            return new TicketDay(Ticket, Day, shares.Where(share => share.Source.Counted).Sum(share => share.Seconds), Attended,
                shares.Sum(share => share.ExcludedSeconds), shares.Sum(share => share.ExcludedSilences), shares);
        }
    }
}
