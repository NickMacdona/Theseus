using System.Collections.ObjectModel;
using System.IO;
using Theseus.App.Services;
using Theseus.Model.Reporting;

namespace Theseus.App.ViewModels;

/// <summary>
/// The morning standup window (1.10): one report, by project and work item, for the span since the last working day began.
/// It is built from records when opened or refreshed, off the board's thread since it reads each card's branches, and
/// written only when Export is pressed (criterion 20).
/// </summary>
public sealed class StandupViewModel : ObservableObject
{
    /// <summary>What the tab with every project says.</summary>
    public const string AllLabel = "All";

    private readonly Func<DateOnly, Func<StandupReport>> _prepare;
    private readonly StandupActions _actions;
    private readonly Func<DateTimeOffset> _now;
    private readonly TimeZoneInfo _zone;
    private StandupReport? _report;
    private DateOnly _day;
    private bool _isOpen;
    private bool _isBusy;
    private string _status = string.Empty;
    private IReadOnlyList<StandupRow> _rows = [];

    /// <summary>Creates the window's model.</summary>
    /// <param name="prepare">
    /// Takes what the report for a day needs from the board, on the board's thread, and returns the work that reads the
    /// records and builds it, which runs off it.
    /// </param>
    /// <param name="actions">The clipboard, the save dialog, the file, the folder and links.</param>
    /// <param name="now">The time now.</param>
    /// <param name="zone">The zone the day is in; this machine's when null.</param>
    public StandupViewModel(Func<DateOnly, Func<StandupReport>> prepare, StandupActions actions, Func<DateTimeOffset> now, TimeZoneInfo? zone = null)
    {
        _prepare = prepare;
        _actions = actions;
        _now = now;
        _zone = zone ?? TimeZoneInfo.Local;
        _day = Today;

        OpenCommand = new RelayCommand(_ => _ = OpenAsync());
        CloseCommand = new RelayCommand(_ => IsOpen = false);
        RefreshCommand = new RelayCommand(_ => _ = LoadAsync(_day), _ => !IsBusy);
        PreviousCommand = new RelayCommand(_ => _ = PreviousAsync(), _ => !IsBusy);
        NextCommand = new RelayCommand(_ => _ = NextAsync(), _ => !IsBusy && StandupDay.Next(_day, Today) is not null);
        CopyCommand = new RelayCommand(_ => Copy(), _ => _report is not null);
        ExportCommand = new RelayCommand(_ => Export(), _ => _report is not null);
        OpenFolderCommand = new RelayCommand(_ => _actions.Reveal(DayReportFile.Folder));
        OpenLinkCommand = new RelayCommand(url =>
        {
            if (url is string link)
            {
                _actions.Open(link);
            }
        });
        SelectTabCommand = new RelayCommand(tab =>
        {
            if (tab is StandupTab chosen)
            {
                Select(chosen);
            }
        });
    }

    /// <summary>Builds today's standup and shows it.</summary>
    public RelayCommand OpenCommand { get; }

    /// <summary>Hides it.</summary>
    public RelayCommand CloseCommand { get; }

    /// <summary>Builds the shown day again (F5).</summary>
    public RelayCommand RefreshCommand { get; }

    /// <summary>The working day before.</summary>
    public RelayCommand PreviousCommand { get; }

    /// <summary>The working day after, up to today.</summary>
    public RelayCommand NextCommand { get; }

    /// <summary>Puts the shown tab on the clipboard as plain text.</summary>
    public RelayCommand CopyCommand { get; }

    /// <summary>Saves the report where the owner chooses, as Markdown or text.</summary>
    public RelayCommand ExportCommand { get; }

    /// <summary>Opens the reports folder.</summary>
    public RelayCommand OpenFolderCommand { get; }

    /// <summary>Opens an item's issue or pull request.</summary>
    public RelayCommand OpenLinkCommand { get; }

    /// <summary>Shows a tab.</summary>
    public RelayCommand SelectTabCommand { get; }

    /// <summary>Whether the window is showing.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        set => Set(ref _isOpen, value);
    }

    /// <summary>Whether it is being built.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set => Set(ref _isBusy, value);
    }

    /// <summary>The day shown, as "Friday 27 November".</summary>
    public string Day => _day.ToString("dddd d MMMM", System.Globalization.CultureInfo.GetCultureInfo("en-GB"));

    /// <summary>Both ends of the span.</summary>
    public string Since => _report is null ? string.Empty : StandupText.Since(_report);

    /// <summary>What was last done, such as where the export went.</summary>
    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    /// <summary>All, each project in the report, and Summary.</summary>
    public ObservableCollection<StandupTab> Tabs { get; } = [];

    /// <summary>The shown tab's rows.</summary>
    public IReadOnlyList<StandupRow> Rows
    {
        get => _rows;
        private set => Set(ref _rows, value);
    }

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_now(), _zone).DateTime);

    /// <summary>Builds today's standup and shows it.</summary>
    public Task OpenAsync()
    {
        if (IsOpen)
        {
            // Already open: the window is raised (MainWindow watches IsOpen), and a load under way is not started again.
            Raise(nameof(IsOpen));

            return IsBusy ? Task.CompletedTask : LoadAsync(Today);
        }

        IsOpen = true;

        return LoadAsync(Today);
    }

    /// <summary>The working day before the one shown.</summary>
    public Task PreviousAsync() => LoadAsync(StandupDay.Previous(_day));

    /// <summary>The working day after the one shown, up to today.</summary>
    public Task NextAsync() => StandupDay.Next(_day, Today) is { } next ? LoadAsync(next) : Task.CompletedTask;

    /// <summary>Builds a day's standup.</summary>
    public async Task LoadAsync(DateOnly day)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        Status = "Reading the records…";

        try
        {
            var build = _prepare(day);
            var report = await Task.Run(build);
            var shown = Tabs.FirstOrDefault(tab => tab.IsSelected);

            _day = day;
            _report = report;
            Tabs.Clear();
            Tabs.Add(new StandupTab(AllLabel, null, isSummary: false));

            foreach (var project in report.Projects.Where(project => project.Name is not null && project.Moved))
            {
                Tabs.Add(new StandupTab(project.Title, project.Name, isSummary: false));
            }

            Tabs.Add(new StandupTab("Summary", null, isSummary: true));
            Select(Tabs.FirstOrDefault(tab => shown is not null && tab.Label == shown.Label) ?? Tabs[0]);
            Status = string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
                                              or AggregateException or System.ComponentModel.Win32Exception)
        {
            // The day shown stays the one its rows are for; the reason is said, and Refresh tries again.
            Theseus.Model.Diagnostics.TheseusLog.Warning(exception, "The standup for {Day} could not be built", day);
            Status = $"Could not read the records for {day.ToString("dddd d MMMM", System.Globalization.CultureInfo.GetCultureInfo("en-GB"))}: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
            Raise(nameof(Day));
            Raise(nameof(Since));
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    private void Select(StandupTab chosen)
    {
        foreach (var tab in Tabs)
        {
            tab.IsSelected = ReferenceEquals(tab, chosen);
        }

        Rows = _report is null ? [] : StandupRows.For(_report, chosen);
    }

    private void Copy()
    {
        if (_report is null)
        {
            return;
        }

        var tab = Tabs.FirstOrDefault(each => each.IsSelected);
        _actions.Copy(tab switch
        {
            { IsSummary: true } => StandupText.OfSummary(_report),
            { Project: { } project } => StandupText.OfProject(_report, project),
            _ => StandupText.Of(_report),
        });
        Status = "Copied as text.";
    }

    private void Export()
    {
        if (_report is null || _actions.ChooseFile(StandupMarkdown.FileName(_report.Span.Day)) is not { } path)
        {
            return;
        }

        var asText = string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase);

        try
        {
            _actions.Write(path, asText ? StandupText.Of(_report) : StandupMarkdown.Of(_report));
            Status = $"Saved to {path}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Status = $"Could not save to {path}: {exception.Message}";
        }
    }
}
