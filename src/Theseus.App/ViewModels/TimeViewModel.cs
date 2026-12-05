using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Theseus.App.Services;
using Theseus.Model.Attention;
using Theseus.Model.Reporting.Time;

namespace Theseus.App.ViewModels;

/// <summary>
/// The Time window: one window over every recorded minute, sliced by range, project, card and clock, grouped two levels
/// deep, and exported to Excel or CSV or copied, all from one query so the screen and the exports cannot disagree
/// . It reads the time records and writes nothing
/// back; the old day report stays beside it for this increment (decision 2).
/// </summary>
public sealed class TimeViewModel : ObservableObject
{
    private readonly Func<TimeRange, TimeData> _load;
    private readonly Func<DateOnly> _today;
    private TimeRange _range;
    private TimeData _data = TimeData.Empty;
    private TimeRange? _loadedFor;
    private TimeTable? _table;
    private bool _isOpen;
    private bool _isDetailed;
    private bool _changingRange;
    private TimeOption<TimeRangeKind> _rangeKind;
    private DateTime? _customFirst;
    private DateTime? _customLast;
    private TimeOption<string?> _project;
    private TimeOption<string?> _card;
    private AttentionKind? _kind;
    private TimeOption<TimeDimension?> _firstGroup;
    private TimeOption<TimeDimension?> _secondGroup;
    private string _search = string.Empty;
    private string _status = string.Empty;
    private string _notice = string.Empty;
    private string _drillLabel = string.Empty;
    private IReadOnlyList<TimeFact>? _drill;
    private bool _everyInterval;

    // Nothing is read until the window is first opened; until then a filter change has nothing to recompute.
    private bool _built;

    /// <summary>Creates the window's model over a function that loads the records for a range.</summary>
    /// <param name="load">Reads every record, with the old report's open time for the range's days. Called on each refresh.</param>
    /// <param name="today">Today's local date.</param>
    public TimeViewModel(Func<TimeRange, TimeData> load, Func<DateOnly> today)
    {
        _load = load;
        _today = today;
        _range = TimeRange.For(TimeRangeKind.Today, today());
        RangeKinds =
        [
            new("Today", TimeRangeKind.Today), new("Yesterday", TimeRangeKind.Yesterday), new("This week", TimeRangeKind.ThisWeek),
            new("Last week", TimeRangeKind.LastWeek), new("This month", TimeRangeKind.ThisMonth), new("Custom", TimeRangeKind.Custom),
        ];
        _rangeKind = RangeKinds[0];
        GroupOptions = [new("(nothing)", null), .. Enum.GetValues<TimeDimension>().Select(dimension => new TimeOption<TimeDimension?>(TimeQuery.NameOf(dimension), dimension))];
        _firstGroup = GroupOptions.First(option => option.Value == TimeDimension.Project);
        _secondGroup = GroupOptions.First(option => option.Value == TimeDimension.Card);
        _project = AllProjects;
        _card = AllCards;
        Projects = [AllProjects];
        Cards = [AllCards];

        OpenCommand = new Command(_ =>
        {
            Refresh();

            if (IsOpen)
            {
                Raise(nameof(IsOpen));
            }

            IsOpen = true;
        });
        CloseCommand = new Command(_ => IsOpen = false);
        RefreshCommand = new Command(_ => Refresh());
        PreviousCommand = new Command(_ => Step(_range.Previous()));
        NextCommand = new Command(_ => Step(_range.Next()), _ => _range.Last < _today(), this);
        SummaryCommand = new Command(_ => IsDetailed = false);
        DetailedCommand = new Command(_ => IsDetailed = true);
        ShowAllCommand = new Command(_ => Drill(null, string.Empty), _ => _drill is not null, this);
        ExportExcelCommand = new Command(_ => ExportExcel(_table, "Time"), _ => _table is not null, this);
        ExportCsvCommand = new Command(_ => ExportCsv(), _ => _table is not null, this);
        CopyMarkdownCommand = new Command(_ => Copy(_table is null ? string.Empty : TimeCopy.Markdown(_table), "the table as Markdown"), _ => _table is not null, this);
        CopyTabSeparatedCommand = new Command(_ => Copy(_table is null ? string.Empty : TimeCopy.TabSeparated(_table), "the table, tab-separated"), _ => _table is not null, this);
        OpenFolderCommand = new Command(_ => Reveal(DayReportFile.Folder));
        ShowIntervalsCommand = new Command(_ => Drill(TickedFacts(), "the ticked rows"), _ => TickedFacts().Count > 0, this);
        OpenCardCommand = new Command(_ => OpenTickedCard(), _ => TickedCard() is not null, this);
        CopyWorklogAttendedCommand = new Command(_ => CopyWorklog(AttentionKind.Attended), _ => TickedFacts().Count > 0, this);
        CopyWorklogMachineCommand = new Command(_ => CopyWorklog(AttentionKind.Machine), _ => TickedFacts().Count > 0, this);
        ExportSelectedCommand = new Command(_ => ExportSelected(), _ => TickedFacts().Count > 0, this);
        ToggleMeasureCommand = new Command(parameter => Toggle((TimeMeasure)parameter!), parameter => parameter is TimeMeasure, this);
    }

    /// <summary>Raised when the columns shown change, so the view can rebuild its list's columns.</summary>
    public event EventHandler? MeasuresChanged;

    /// <summary>Asks where to save a file: the suggested name and the dialog's filter; null when cancelled. Set by the window.</summary>
    public Func<string, string, string?>? AskSavePath { get; set; }

    /// <summary>Puts text on the clipboard. Set by the window.</summary>
    public Action<string>? SetClipboard { get; set; }

    /// <summary>Shows a card on the board, by key. Set by the shell.</summary>
    public Action<string>? ShowCard { get; set; }

    /// <summary>Shows the window and builds it.</summary>
    public Command OpenCommand { get; }

    /// <summary>Hides it.</summary>
    public Command CloseCommand { get; }

    /// <summary>Reads the records again (F5).</summary>
    public Command RefreshCommand { get; }

    /// <summary>The same span, one step earlier.</summary>
    public Command PreviousCommand { get; }

    /// <summary>The same span, one step later, up to today.</summary>
    public Command NextCommand { get; }

    /// <summary>Shows the Summary tab.</summary>
    public Command SummaryCommand { get; }

    /// <summary>Shows the Detailed tab.</summary>
    public Command DetailedCommand { get; }

    /// <summary>Leaves a drill-down: the Detailed tab shows every interval again.</summary>
    public Command ShowAllCommand { get; }

    /// <summary>Export to Excel (Ctrl+E).</summary>
    public Command ExportExcelCommand { get; }

    /// <summary>Export CSV: the current tab as shown.</summary>
    public Command ExportCsvCommand { get; }

    /// <summary>Copies the table as Markdown.</summary>
    public Command CopyMarkdownCommand { get; }

    /// <summary>Copies the table, tab-separated.</summary>
    public Command CopyTabSeparatedCommand { get; }

    /// <summary>Opens the reports folder.</summary>
    public Command OpenFolderCommand { get; }

    /// <summary>Shows the intervals under the ticked rows.</summary>
    public Command ShowIntervalsCommand { get; }

    /// <summary>Shows the ticked rows' card on the board.</summary>
    public Command OpenCardCommand { get; }

    /// <summary>Copies the ticked rows as worklog text, on attended time.</summary>
    public Command CopyWorklogAttendedCommand { get; }

    /// <summary>Copies the ticked rows as worklog text, on machine time.</summary>
    public Command CopyWorklogMachineCommand { get; }

    /// <summary>Exports the ticked rows to Excel.</summary>
    public Command ExportSelectedCommand { get; }

    /// <summary>Shows or hides a column, from the column chooser.</summary>
    public Command ToggleMeasureCommand { get; }

    /// <summary>The ranges offered.</summary>
    public IReadOnlyList<TimeOption<TimeRangeKind>> RangeKinds { get; }

    /// <summary>The groupings offered.</summary>
    public IReadOnlyList<TimeOption<TimeDimension?>> GroupOptions { get; }

    /// <summary>The projects in the records, after All.</summary>
    public ObservableCollection<TimeOption<string?>> Projects { get; }

    /// <summary>The cards in the records, after All.</summary>
    public ObservableCollection<TimeOption<string?>> Cards { get; }

    /// <summary>The Summary rows, total last.</summary>
    public ObservableCollection<TimeRowViewModel> Rows { get; } = [];

    /// <summary>The Detailed rows: every interval, or the drill-down's.</summary>
    public ObservableCollection<TimeDetailRowViewModel> Details { get; } = [];

    /// <summary>The columns shown on the Summary tab, in order.</summary>
    public ObservableCollection<TimeMeasure> Measures { get; } = [.. TimeMeasures.Default];

    /// <summary>The last query's result.</summary>
    public TimeTable? Table => _table;

    /// <summary>Whether the window is showing.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        set => Set(ref _isOpen, value);
    }

    /// <summary>Whether the Detailed tab is showing rather than the Summary.</summary>
    public bool IsDetailed
    {
        get => _isDetailed;
        set
        {
            if (Set(ref _isDetailed, value))
            {
                Raise(nameof(IsSummary));
            }
        }
    }

    /// <summary>Whether the Summary tab is showing.</summary>
    public bool IsSummary => !_isDetailed;

    /// <summary>The range, as the filter bar shows it.</summary>
    public string RangeLabel => _range.Label;

    /// <summary>The range's kind.</summary>
    public TimeOption<TimeRangeKind> RangeKind
    {
        get => _rangeKind;
        set
        {
            if (!Set(ref _rangeKind, value) || _changingRange)
            {
                return;
            }

            Raise(nameof(IsCustom));

            if (value.Value == TimeRangeKind.Custom)
            {
                _customFirst = _range.First.ToDateTime(TimeOnly.MinValue);
                _customLast = _range.Last.ToDateTime(TimeOnly.MinValue);
                Raise(nameof(CustomFirst));
                Raise(nameof(CustomLast));

                return;
            }

            Step(TimeRange.For(value.Value, _today()), keepKind: true);
        }
    }

    /// <summary>Whether the custom range's days are shown.</summary>
    public bool IsCustom => _rangeKind.Value == TimeRangeKind.Custom;

    /// <summary>The custom range's first day.</summary>
    public DateTime? CustomFirst
    {
        get => _customFirst;
        set
        {
            if (Set(ref _customFirst, value))
            {
                ApplyCustom();
            }
        }
    }

    /// <summary>The custom range's last day.</summary>
    public DateTime? CustomLast
    {
        get => _customLast;
        set
        {
            if (Set(ref _customLast, value))
            {
                ApplyCustom();
            }
        }
    }

    /// <summary>The project filter.</summary>
    public TimeOption<string?> Project
    {
        get => _project;
        set
        {
            if (value is not null && Set(ref _project, value))
            {
                Recompute();
            }
        }
    }

    /// <summary>The card filter.</summary>
    public TimeOption<string?> Card
    {
        get => _card;
        set
        {
            if (value is not null && Set(ref _card, value))
            {
                Recompute();
            }
        }
    }

    /// <summary>Both clocks.</summary>
    public bool IsBoth
    {
        get => _kind is null;
        set
        {
            if (value)
            {
                Kind(null);
            }
        }
    }

    /// <summary>Attended time only.</summary>
    public bool IsAttendedOnly
    {
        get => _kind == AttentionKind.Attended;
        set
        {
            if (value)
            {
                Kind(AttentionKind.Attended);
            }
        }
    }

    /// <summary>Machine time only.</summary>
    public bool IsMachineOnly
    {
        get => _kind == AttentionKind.Machine;
        set
        {
            if (value)
            {
                Kind(AttentionKind.Machine);
            }
        }
    }

    /// <summary>The outer grouping.</summary>
    public TimeOption<TimeDimension?> FirstGroup
    {
        get => _firstGroup;
        set
        {
            if (value is not null && Set(ref _firstGroup, value))
            {
                Recompute();
            }
        }
    }

    /// <summary>The inner grouping.</summary>
    public TimeOption<TimeDimension?> SecondGroup
    {
        get => _secondGroup;
        set
        {
            if (value is not null && Set(ref _secondGroup, value))
            {
                Recompute();
            }
        }
    }

    /// <summary>The Detailed tab's search text.</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (Set(ref _search, value ?? string.Empty))
            {
                FillDetails();
            }
        }
    }

    /// <summary>Whether the workbook's Rows sheet holds every interval rather than a row per day per card (decision 18).</summary>
    public bool EveryInterval
    {
        get => _everyInterval;
        set => Set(ref _everyInterval, value);
    }

    /// <summary>What the Detailed tab is narrowed to, or empty when it shows everything.</summary>
    public string DrillLabel
    {
        get => _drillLabel;
        private set => Set(ref _drillLabel, value);
    }

    /// <summary>The status bar: data range, coverage, gaps not measured and the caveats.</summary>
    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    /// <summary>What the last action did, or why it could not.</summary>
    public string Notice
    {
        get => _notice;
        private set => Set(ref _notice, value);
    }

    /// <summary>How many intervals are ticked, as the command bar says it.</summary>
    public string TickedText => TickedFacts() is { Count: > 0 } ticked ? $"{ticked.Count} intervals ticked" : "Nothing ticked";

    /// <summary>Reads the records again and builds the view.</summary>
    public void Refresh()
    {
        _loadedFor = null;
        _built = true;
        Recompute();
    }

    /// <summary>Shows the intervals under a Summary row on the Detailed tab: from a total to its intervals.</summary>
    public void DrillInto(TimeRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);

        Drill(row.Row.Facts, row.IsTotal ? "the total" : string.Join(" › ", row.Row.Path));
    }

    /// <summary>The intervals beneath the ticked rows of both tabs, each once.</summary>
    public IReadOnlyList<TimeFact> TickedFacts() =>
    [
        .. Rows.Where(row => row.IsTicked).SelectMany(row => row.Row.Facts)
            .Concat(Details.Where(row => row.IsTicked).Select(row => row.Fact))
            .Distinct(),
    ];

    private TimeQuery Query()
    {
        List<TimeDimension> groupBy = [.. new[] { _firstGroup.Value, _secondGroup.Value }.OfType<TimeDimension>().Distinct()];

        return new TimeQuery(new TimeFilter(_range, _project.Value, _card.Value, _kind), groupBy, [.. Measures]);
    }

    private void Recompute()
    {
        if (!_built)
        {
            return;
        }

        try
        {
            if (_loadedFor != _range)
            {
                _data = _load(_range);
                _loadedFor = _range;
                FillChoices();
            }

            _table = Query().Run(_data);
            Status = string.Join("  |  ", TimeCaveats.For(_data, _table));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Notice = "The time records could not be read: " + exception.Message;

            return;
        }

        Rows.Clear();
        List<TimeRowViewModel> parents = new List<TimeRowViewModel>();

        foreach (TimeRow row in _table.Rows)
        {
            TimeRowViewModel? parent = row.Level > 0 ? parents[row.Level - 1] : null;
            TimeRowViewModel model = new TimeRowViewModel(row, parent, TicksChanged);

            if (parents.Count > row.Level)
            {
                parents[row.Level] = model;
            }
            else
            {
                parents.Add(model);
            }

            Rows.Add(model);
        }

        Rows.Add(new TimeRowViewModel(_table.Total, null, TicksChanged));
        _drill = null;
        DrillLabel = string.Empty;
        FillDetails();
        Raise(nameof(RangeLabel));
        Raise(nameof(Table));
        TicksChanged();
    }

    private void FillChoices()
    {
        IEnumerable<TimeOption<string?>> projects = _data.Facts.Select(fact => fact.Project).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).Select(project => new TimeOption<string?>(project, project));
        Replace(Projects, [AllProjects, .. projects, new TimeOption<string?>(TimeLabels.NoProject, TimeLabels.NoProject)], _project, value => _project = value, nameof(Project));

        IOrderedEnumerable<TimeOption<string?>> cards = _data.Facts.Where(fact => _range.Contains(fact.Day)).GroupBy(fact => fact.Card, StringComparer.OrdinalIgnoreCase)
            .Select(group => new TimeOption<string?>(group.First().CardTitle, group.Key)).OrderBy(option => option.Label, StringComparer.OrdinalIgnoreCase);
        Replace(Cards, [AllCards, .. cards], _card, value => _card = value, nameof(Card));
    }

    private void Replace(
        ObservableCollection<TimeOption<string?>> list, List<TimeOption<string?>> options, TimeOption<string?> current, Action<TimeOption<string?>> keep, string property)
    {
        list.Clear();

        foreach (TimeOption<string?> option in options)
        {
            list.Add(option);
        }

        TimeOption<string?>? same = options.FirstOrDefault(option => string.Equals(option.Value, current.Value, StringComparison.OrdinalIgnoreCase));

        if (same is null)
        {
            keep(options[0]);
        }
        else
        {
            keep(same);
        }

        Raise(property);
    }

    private void FillDetails()
    {
        Details.Clear();

        foreach (TimeFact? fact in (_drill ?? _table?.Facts ?? []).OrderBy(fact => fact.Start))
        {
            TimeDetailRowViewModel row = new TimeDetailRowViewModel(fact, TicksChanged);

            if (row.Matches(_search))
            {
                Details.Add(row);
            }
        }
    }

    private void Drill(IReadOnlyList<TimeFact>? facts, string label)
    {
        _drill = facts;
        DrillLabel = facts is null ? string.Empty : $"Showing the {facts.Count} intervals under {label}.";
        FillDetails();

        if (facts is not null)
        {
            IsDetailed = true;
        }
    }

    private void TicksChanged()
    {
        Raise(nameof(TickedText));
    }

    private void Kind(AttentionKind? kind)
    {
        if (_kind == kind)
        {
            return;
        }

        _kind = kind;
        Raise(nameof(IsBoth));
        Raise(nameof(IsAttendedOnly));
        Raise(nameof(IsMachineOnly));
        Recompute();
    }

    private void Step(TimeRange range, bool keepKind = false)
    {
        _range = range;

        if (!keepKind)
        {
            _changingRange = true;
            RangeKind = RangeKinds.First(option => option.Value == range.Kind);
            _changingRange = false;
            Raise(nameof(IsCustom));
        }

        _customFirst = range.First.ToDateTime(TimeOnly.MinValue);
        _customLast = range.Last.ToDateTime(TimeOnly.MinValue);
        Raise(nameof(CustomFirst));
        Raise(nameof(CustomLast));
        Recompute();
    }

    private void ApplyCustom()
    {
        if (_customFirst is { } first && _customLast is { } last && IsCustom)
        {
            TimeRange range = TimeRange.Custom(DateOnly.FromDateTime(first), DateOnly.FromDateTime(last));

            if (range != _range)
            {
                _range = range;
                Recompute();
            }
        }
    }

    private void Toggle(TimeMeasure measure)
    {
        if (Measures.Contains(measure))
        {
            if (Measures.Count == 1)
            {
                Notice = "At least one column stays shown.";

                return;
            }

            Measures.Remove(measure);
        }
        else
        {
            List<TimeMeasure> shown = TimeMeasures.All.Where(each => each == measure || Measures.Contains(each)).ToList();
            Measures.Clear();

            foreach (TimeMeasure each in shown)
            {
                Measures.Add(each);
            }
        }

        Recompute();
        MeasuresChanged?.Invoke(this, EventArgs.Empty);
    }

    private TimeExcelGrain Grain => _everyInterval ? TimeExcelGrain.Intervals : TimeExcelGrain.DayPerCard;

    private void ExportExcel(TimeTable? table, string name)
    {
        if (table is null || AskSavePath?.Invoke(FileName(name, "xlsx"), "Excel workbook (*.xlsx)|*.xlsx") is not { } path)
        {
            return;
        }

        Save(path, stream => TimeExcel.Write(table, table.Facts, Grain, TimeCaveats.For(_data, table), DateTimeOffset.Now, stream));
    }

    private void ExportSelected()
    {
        IReadOnlyList<TimeFact> ticked = TickedFacts();
        HashSet<string> cards = ticked.Select(fact => fact.Card).ToHashSet(StringComparer.OrdinalIgnoreCase);
        TimeData data = _data with { Facts = ticked, Runs = [.. _data.Runs.Where(run => cards.Contains(run.Card))], Open = [.. _data.Open.Where(open => cards.Contains(open.Card))] };

        ExportExcel(Query().Run(data), "Time selected");
    }

    private void ExportCsv()
    {
        if (_table is null || AskSavePath?.Invoke(FileName(IsDetailed ? "Time intervals" : "Time", "csv"), "CSV file (*.csv)|*.csv") is not { } path)
        {
            return;
        }

        string text = IsDetailed ? TimeCsv.Detail(Details.Select(row => row.Fact)) : TimeCsv.Summary(_table);
        Save(path, stream =>
        {
            using StreamWriter writer = new StreamWriter(stream, TimeCsv.Encoding, leaveOpen: true);
            writer.Write(text);
        });
    }

    private void Save(string path, Action<Stream> write)
    {
        try
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
            }

            using (FileStream stream = File.Create(path))
            {
                write(stream);
            }

            Notice = $"Saved to {path}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Notice = $"Could not save to {path}: {exception.Message}";
        }
    }

    private string FileName(string name, string extension) =>
        string.Create(CultureInfo.InvariantCulture, $"{name} {_range.First:yyyy-MM-dd}{(_range.Days > 1 ? $" to {_range.Last:yyyy-MM-dd}" : string.Empty)}.{extension}");

    private void Copy(string text, string what)
    {
        if (text.Length == 0 || SetClipboard is null)
        {
            return;
        }

        SetClipboard(text);
        Notice = $"Copied {what}.";
    }

    private void CopyWorklog(AttentionKind kind) =>
        Copy(WorklogText.For(TickedFacts(), kind, _table?.AttendedNotMeasured ?? false),
            kind == AttentionKind.Attended ? "the worklog text, on attended time" : "the worklog text, on machine time");

    private string? TickedCard()
    {
        List<string> cards = TickedFacts().Select(fact => fact.Card).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        return cards.Count == 1 && !cards[0].Contains(':', StringComparison.Ordinal) ? cards[0] : null;
    }

    private void OpenTickedCard()
    {
        if (TickedCard() is { } card)
        {
            ShowCard?.Invoke(card);
        }
    }

    private static TimeOption<string?> AllProjects { get; } = new("All projects", null);

    private static TimeOption<string?> AllCards { get; } = new("All cards", null);

    private static void Reveal(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or IOException)
        {
            // Nothing to be done about a folder that will not open, and nothing worth saying.
        }
    }
}
