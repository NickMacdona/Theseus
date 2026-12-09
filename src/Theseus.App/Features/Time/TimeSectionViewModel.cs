using System.Collections.ObjectModel;
using System.Globalization;
using Theseus.App.ViewModels;
using Theseus.Core.AgentTime;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Time;

/// <summary>
/// The drawer's "Time" section for the card on show: both figures, the estimate against actual,
/// the ticket the time goes to, and every session and sub-agent with whether it counts and why.
/// </summary>
internal sealed class TimeSectionViewModel : ObservableObject
{
    private readonly AgentTimeService _service;
    private readonly IRefreshRequests _refresh;
    private readonly Func<string, string?> _firstIssueKey;
    private volatile string? _key;
    private CardTimeFigures? _figures;
    private string _agent = string.Empty;
    private string _attended = string.Empty;
    private string _measuring = string.Empty;
    private string _silences = string.Empty;
    private string _difference = string.Empty;
    private string _ticketNow = string.Empty;
    private string _estimateText = string.Empty;
    private string _ticketText = string.Empty;
    private string _failure = string.Empty;
    private bool _isOver;
    private bool _estimateEdited;
    private bool _ticketEdited;

    /// <param name="firstIssueKey">The first issue key of a card, read on the UI thread.</param>
    public TimeSectionViewModel(AgentTimeService service, IRefreshRequests refresh, Func<string, string?> firstIssueKey)
    {
        _service = service;
        _refresh = refresh;
        _firstIssueKey = firstIssueKey;

        SaveEstimateCommand = new TimeCommand(_ => SaveEstimateAsync(), _ => _key is not null);
        SetTicketCommand = new TimeCommand(_ => SetTicketAsync(_ticketText), _ => _key is not null && !string.IsNullOrWhiteSpace(_ticketText));
        FollowCardCommand = new TimeCommand(_ => SetTicketAsync(null), _ => _key is not null && _figures?.Data.OwnerTicket is not null);
    }

    /// <summary>The card on show, read by the refresh off the UI thread.</summary>
    public string? ShownKey => _key;

    public ObservableCollection<object> Sources { get; } = [];

    public ObservableCollection<object> TicketHistory { get; } = [];

    public TimeCommand SaveEstimateCommand { get; }

    public TimeCommand SetTicketCommand { get; }

    public TimeCommand FollowCardCommand { get; }

    public string Agent
    {
        get => _agent;
        private set => Set(ref _agent, value);
    }

    public string Attended
    {
        get => _attended;
        private set => Set(ref _attended, value);
    }

    /// <summary>Progress of the first measuring of this card's transcripts, or empty.</summary>
    public string Measuring
    {
        get => _measuring;
        private set => Set(ref _measuring, value);
    }

    /// <summary>How many silences over the limit were excluded and their size, or empty.</summary>
    public string Silences
    {
        get => _silences;
        private set => Set(ref _silences, value);
    }

    /// <summary>Each excluded silence, oldest first.</summary>
    public ObservableCollection<object> SilenceRows { get; } = [];

    public string Difference
    {
        get => _difference;
        private set => Set(ref _difference, value);
    }

    public bool IsOver
    {
        get => _isOver;
        private set => Set(ref _isOver, value);
    }

    public string TicketNow
    {
        get => _ticketNow;
        private set => Set(ref _ticketNow, value);
    }

    /// <summary>The estimate in hours, as typed.</summary>
    public string EstimateText
    {
        get => _estimateText;
        set
        {
            if (Set(ref _estimateText, value))
            {
                _estimateEdited = true;
            }
        }
    }

    /// <summary>The ticket to put this card's time on from now, as typed.</summary>
    public string TicketText
    {
        get => _ticketText;
        set
        {
            if (Set(ref _ticketText, value))
            {
                _ticketEdited = true;
            }
        }
    }

    public string Failure
    {
        get => _failure;
        private set => Set(ref _failure, value);
    }

    /// <summary>Follows the drawer to another card and shows its figures as they stand. Call on the UI thread.</summary>
    public async Task ShowAsync(string? key)
    {
        _key = string.IsNullOrEmpty(key) ? null : key;
        _figures = null;
        _estimateEdited = false;
        _ticketEdited = false;
        Failure = string.Empty;
        Apply(_key, null);

        if (_key is { } shown)
        {
            await ReloadAsync(shown);
        }
    }

    /// <summary>Shows a card's figures, if that card is still the one on show. Call on the UI thread.</summary>
    public void Apply(string? key, CardTimeFigures? figures)
    {
        if (!string.Equals(key, _key, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _figures = figures;

        if (figures is null)
        {
            Agent = string.Empty;
            Attended = string.Empty;
            Measuring = string.Empty;
            Silences = string.Empty;
            Difference = string.Empty;
            TicketNow = string.Empty;
            IsOver = false;
            InPlace.Update(Sources, []);
            InPlace.Update(SilenceRows, []);
            InPlace.Update(TicketHistory, []);
            SetTyped(string.Empty, string.Empty);

            return;
        }

        CardTimeData data = figures.Data;
        TimeZoneInfo zone = _service.Zone;

        Agent = TimeWords.Agent(figures);
        Attended = TimeWords.Attended(figures);
        Measuring = figures.Progress;
        Silences = TimeWords.Silences(figures);
        Difference = TimeWords.Difference(figures);
        IsOver = figures.OverEstimate;
        TicketNow = data.CurrentTicket is { } ticket
            ? $"Time goes to {ticket} ({(data.OwnerTicket is null ? "the card's first issue key" : "set by you")})."
            : "Time goes to no ticket: the card has no issue key and none is set here.";

        InPlace.Update(Sources, [.. figures.Sources.Select(source => (object)TimeSourceRow.From(source, zone))]);
        InPlace.Update(SilenceRows, [.. figures.Silences.Select(silence => (object)TimeSilenceRow.From(silence, zone))]);
        InPlace.Update(TicketHistory,
            [.. data.TicketHistory.Select((change, index) => (object)TimeTicketRow.From(change, index == 0, zone))]);
        SetTyped(data.EstimateHours?.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty, data.OwnerTicket ?? string.Empty);
    }

    public async Task SaveEstimateAsync()
    {
        if (_key is not { } key)
        {
            return;
        }

        double? hours = null;

        if (!string.IsNullOrWhiteSpace(_estimateText))
        {
            if (!double.TryParse(_estimateText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
                || !double.IsFinite(parsed) || parsed < 0)
            {
                Failure = $"'{_estimateText}' is not an estimate. Give hours as a number, such as 6 or 7.5, or leave it empty for none.";

                return;
            }

            hours = parsed;
        }

        if (await ChangeAsync(key, "estimate", () => _service.SetEstimateAsync(key, hours, CancellationToken.None)))
        {
            _estimateEdited = false;
            await ReloadAsync(key);
        }
    }

    /// <param name="ticket">Null goes back to the card's first issue key.</param>
    public async Task SetTicketAsync(string? ticket)
    {
        if (_key is not { } key)
        {
            return;
        }

        string? first = _firstIssueKey(key);

        if (await ChangeAsync(key, "ticket", () => _service.SetTicketAsync(key, ticket, first, CancellationToken.None)))
        {
            _ticketEdited = false;
            await ReloadAsync(key);
        }
    }

    private async Task<bool> ChangeAsync(string key, string what, Func<Task> change)
    {
        Failure = string.Empty;

        try
        {
            await Task.Run(change);
            _refresh.Request($"the owner changed the {what} of {key}");

            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failure = $"The {what} of {key} was not saved: {exception.Message}";

            return false;
        }
    }

    private async Task ReloadAsync(string key)
    {
        try
        {
            Apply(key, await Task.Run(() => _service.FiguresAsync(key, CancellationToken.None)));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failure = $"The time of {key} could not be read: {exception.Message}";
        }
    }

    // What the owner is typing is theirs until they save it or move to another card.
    private void SetTyped(string estimate, string ticket)
    {
        if (!_estimateEdited)
        {
            Set(ref _estimateText, estimate, nameof(EstimateText));
        }

        if (!_ticketEdited)
        {
            Set(ref _ticketText, ticket, nameof(TicketText));
        }
    }
}
