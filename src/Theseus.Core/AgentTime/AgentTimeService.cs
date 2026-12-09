using Theseus.Core.Abstractions;
using Theseus.Core.Domain;
using Theseus.Core.Liveness;

namespace Theseus.Core.AgentTime;

/// <summary>One source's time on a card, with sleep taken out.</summary>
public sealed record SourceFigure(MeasuredSource Source, double Seconds);

/// <summary>
/// A card's two figures. Agent time is every session in full plus every counted sub-agent in
/// full; attended time is what the board sampled at the card's terminal. They are never added.
/// </summary>
public sealed record CardTimeFigures(
    string CardKey,
    bool Measuring,
    string Progress,
    double AgentTodaySeconds,
    double AgentTotalSeconds,
    double AttendedTodaySeconds,
    double AttendedTotalSeconds,
    bool ContainsLongGap,
    CardTimeData Data,
    IReadOnlyList<SourceFigure> Sources)
{
    public double? EstimateSeconds => Data.EstimateHours is { } hours ? hours * 3600 : null;

    /// <summary>Estimate less actual: negative once the card is over its estimate. Null without an estimate.</summary>
    public double? RemainingSeconds => EstimateSeconds is { } estimate ? estimate - AgentTotalSeconds : null;

    public bool OverEstimate => RemainingSeconds < 0;
}

/// <summary>One source's seconds within one ticket and local day.</summary>
public sealed record SourceShare(string CardKey, MeasuredSource Source, double Seconds);

/// <param name="Ticket">Null is time on cards with no ticket.</param>
/// <param name="AgentSeconds">The sessions and the counted sub-agents; not the sub-agents that only read.</param>
/// <param name="Shares">Every source with time in this cell, counted or not.</param>
public sealed record TicketDay(
    string? Ticket, DateOnly Day, double AgentSeconds, double AttendedSeconds, IReadOnlyList<SourceShare> Shares);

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

            foreach (MeasuredSource source in snapshot.Sources)
            {
                foreach ((string? ticket, DateOnly day, double seconds) in Split(TimeArithmetic.Awake(source.Spans, sleeps), data, from, to))
                {
                    CellFor(ticket, day).Add(cardKey, source, seconds);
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
        double total = 0;
        double todaySeconds = 0;

        foreach (MeasuredSource source in snapshot.Sources)
        {
            IReadOnlyList<UtcSpan> awake = TimeArithmetic.Awake(source.Spans, sleeps);
            double seconds = TimeArithmetic.Seconds(awake);
            sources.Add(new SourceFigure(source, seconds));

            if (source.Counted)
            {
                total += seconds;
                todaySeconds += TimeArithmetic.SecondsOn(awake, today, _zone);
            }
        }

        IReadOnlyList<UtcSpan> attended = _attended.For(snapshot.CardKey);
        string progress = snapshot.Measuring
            ? $"measuring: {snapshot.SessionsMeasured} of {snapshot.SessionsToMeasure} session(s), {snapshot.BytesRead / (1024.0 * 1024.0):0.0} MB read"
            : string.Empty;

        return new CardTimeFigures(snapshot.CardKey, snapshot.Measuring, progress, todaySeconds, total,
            TimeArithmetic.SecondsOn(attended, today, _zone), TimeArithmetic.Seconds(attended),
            snapshot.Sources.Any(source => source.Counted && source.ContainsLongGap), data, sources);
    }

    private sealed class Cell(string? ticket, DateOnly day)
    {
        private readonly Dictionary<(string Card, string Session, string? Agent), (MeasuredSource Source, double Seconds)> _shares = [];

        public string? Ticket { get; } = ticket;

        public DateOnly Day { get; } = day;

        public double Attended { get; set; }

        public void Add(string cardKey, MeasuredSource source, double seconds)
        {
            (string, string, string?) key = (cardKey, source.SessionId, source.AgentId);
            _shares[key] = (source, _shares.TryGetValue(key, out (MeasuredSource Source, double Seconds) had) ? had.Seconds + seconds : seconds);
        }

        public TicketDay ToTicketDay()
        {
            List<SourceShare> shares = [.. _shares.Select(share => new SourceShare(share.Key.Card, share.Value.Source, share.Value.Seconds))];

            return new TicketDay(Ticket, Day, shares.Where(share => share.Source.Counted).Sum(share => share.Seconds), Attended, shares);
        }
    }
}
