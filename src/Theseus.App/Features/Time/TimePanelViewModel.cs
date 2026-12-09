using System.Collections.ObjectModel;
using System.Globalization;
using Theseus.App.ViewModels;
using Theseus.Core.AgentTime;

namespace Theseus.App.Features.Time;

/// <summary>What a refresh read for the panel, off the UI thread.</summary>
internal sealed record TimePanelData(DateOnly From, DateOnly To, IReadOnlyList<TicketDay> Table, IReadOnlyList<ExportRecord> Exports);

/// <summary>
/// The "Time" side panel: both figures per ticket per local day for a chosen range, the export of
/// agent time for that range, and the past exports with Post where the pack offers it.
/// </summary>
internal sealed class TimePanelViewModel : ObservableObject
{
    public const int ExportsShown = 20;

    private const string DayFormat = "yyyy-MM-dd";

    private readonly AgentTimeService _service;
    private readonly TimeExporter _exporter;
    private readonly TimeExportLedger _ledger;
    private readonly TimePoster _poster;
    private readonly Lock _rangeGate = new();
    private (DateOnly From, DateOnly To)? _range;
    private string _fromText;
    private string _toText;
    private string _summary = string.Empty;
    private string _status = string.Empty;
    private string _failure = string.Empty;
    private bool _isBusy;

    public TimePanelViewModel(AgentTimeService service, TimeExporter exporter, TimeExportLedger ledger, TimePoster poster)
    {
        _service = service;
        _exporter = exporter;
        _ledger = ledger;
        _poster = poster;

        DateOnly today = service.Today;
        _fromText = today.AddDays(-6).ToString(DayFormat, CultureInfo.InvariantCulture);
        _toText = today.ToString(DayFormat, CultureInfo.InvariantCulture);
        _range = (today.AddDays(-6), today);

        ExportCommand = new TimeCommand(_ => ExportAsync(), _ => !_isBusy && Range is not null);
        PostCommand = new TimeCommand(parameter => PostAsync(parameter as string), parameter => !_isBusy && parameter is string);
    }

    public ObservableCollection<object> Rows { get; } = [];

    public ObservableCollection<object> Exports { get; } = [];

    public TimeCommand ExportCommand { get; }

    public TimeCommand PostCommand { get; }

    public bool CanPost => _poster.IsAvailable;

    /// <summary>What Post does, or why there is none.</summary>
    public string PostingNote => _poster.Availability;

    /// <summary>The range on show, or null while what is typed is not a range. Read by the refresh off the UI thread.</summary>
    public (DateOnly From, DateOnly To)? Range
    {
        get
        {
            lock (_rangeGate)
            {
                return _range;
            }
        }
    }

    public string FromText
    {
        get => _fromText;
        set
        {
            if (Set(ref _fromText, value))
            {
                ReadRange();
            }
        }
    }

    public string ToText
    {
        get => _toText;
        set
        {
            if (Set(ref _toText, value))
            {
                ReadRange();
            }
        }
    }

    public string Summary
    {
        get => _summary;
        private set => Set(ref _summary, value);
    }

    /// <summary>What the last export or post did.</summary>
    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public string Failure
    {
        get => _failure;
        private set => Set(ref _failure, value);
    }

    /// <summary>Reads the table for the range on show and the past exports. Runs off the UI thread.</summary>
    public async Task<TimePanelData?> GatherAsync(CancellationToken cancellationToken)
    {
        if (Range is not { } range)
        {
            return null;
        }

        IReadOnlyList<TicketDay> table = await _service.TableAsync(range.From, range.To, toNow: true, cancellationToken).ConfigureAwait(false);
        ExportLedgerData ledger = await _ledger.ReadAsync(cancellationToken).ConfigureAwait(false);

        return new TimePanelData(range.From, range.To, table, ledger.Exports);
    }

    /// <summary>Shows what a refresh read, if the range is still the one it read for. Call on the UI thread.</summary>
    public void Apply(TimePanelData? data)
    {
        if (data is null || Range is not { } range || range != (data.From, data.To))
        {
            return;
        }

        InPlace.Update(Rows, [.. data.Table.Select(cell => (object)TimeDayRow.From(cell))]);
        InPlace.Update(Exports,
        [
            .. data.Exports.OrderByDescending(export => export.CreatedUtc).Take(ExportsShown)
                .Select(export => (object)TimeExportRow.From(export, _poster.IsAvailable, _service.Zone, PostCommand)),
        ]);

        Summary = data.Table.Count == 0
            ? "No time in this range."
            : $"Agent {TimeArithmetic.Text(data.Table.Sum(cell => cell.AgentSeconds))}, attended {TimeArithmetic.Text(data.Table.Sum(cell => cell.AttendedSeconds))}, over {data.Table.Count} ticket-day(s)."
              + (data.Table.Sum(cell => cell.ExcludedSeconds) is > 0 and double excluded
                  ? $" Silences over the limit excluded: {TimeArithmetic.Text(excluded)}, never in agent time."
                  : string.Empty);
    }

    public async Task ExportAsync()
    {
        if (Range is not { } range || _isBusy)
        {
            return;
        }

        await RunAsync(async () =>
        {
            TimeExportResult result = await Task.Run(() => _exporter.ExportAsync(range.From, range.To, CancellationToken.None));
            Status = Describe(result);
        }, "The export failed");
    }

    public async Task PostAsync(string? exportId)
    {
        if (exportId is null || _isBusy)
        {
            return;
        }

        await RunAsync(async () =>
        {
            TimePostOutcome outcome = await Task.Run(() => _poster.PostAsync(exportId, CancellationToken.None));
            Status = outcome.Url is { } url ? $"{outcome.Text} {url}" : outcome.Text;
        }, "The post failed");
    }

    private static string Describe(TimeExportResult result)
    {
        TimeExportDocument document = result.Document;

        if (result.Path is not { } path)
        {
            return "Nothing new to export: every day in this range was already exported at its current figure.";
        }

        string deltas = document.Entries.Count(entry => entry.IsDelta) is > 0 and int count
            ? $" {count} of them carry only what was added since an earlier export."
            : string.Empty;
        string corrections = document.Corrections.Count > 0
            ? " Not exported, because the figure is now lower than was already exported: "
              + string.Join("; ", document.Corrections.Select(correction =>
                  $"{correction.Ticket} {correction.Day:yyyy-MM-dd} ({TimeArithmetic.Text(correction.DifferenceSeconds)} less)"))
              + "."
            : string.Empty;
        string noTicket = document.NoTicket.Count > 0
            ? $" {document.NoTicket.Count} day(s) of time with no ticket are listed for information."
            : string.Empty;

        return $"Exported {document.Entries.Count} entr{(document.Entries.Count == 1 ? "y" : "ies")}, {TimeArithmetic.Text(document.AgentSeconds)} of agent time, to {path}.{deltas}{corrections}{noTicket}";
    }

    private async Task RunAsync(Func<Task> work, string failed)
    {
        _isBusy = true;
        Failure = string.Empty;

        try
        {
            await work();
            Apply(await Task.Run(() => GatherAsync(CancellationToken.None)));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failure = $"{failed}: {exception.Message}";
        }
        finally
        {
            _isBusy = false;
        }
    }

    private void ReadRange()
    {
        bool valid = DateOnly.TryParseExact(_fromText.Trim(), DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly from)
                     & DateOnly.TryParseExact(_toText.Trim(), DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly to);

        lock (_rangeGate)
        {
            _range = valid && from <= to ? (from, to) : null;
        }

        if (valid && from <= to)
        {
            Failure = string.Empty;
            _ = ReloadAsync();
        }
        else
        {
            Failure = $"'{_fromText}' to '{_toText}' is not a range of days. Give both as {DayFormat}, the first no later than the second.";
        }
    }

    private async Task ReloadAsync()
    {
        try
        {
            Apply(await Task.Run(() => GatherAsync(CancellationToken.None)));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failure = $"The time for this range could not be read: {exception.Message}";
        }
    }
}
