using System.Collections.ObjectModel;
using System.Windows.Input;
using Theseus.App.Features.Stream;
using Theseus.App.ViewModels;
using Theseus.Core.Diagnostics;
using Theseus.Core.Lineage;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;

namespace Theseus.App.Features.Lineage;

/// <summary>
/// The drawer's Lineage section for the card on show: its checkpoints, where it came from, what was
/// forked from it, and the three things the owner can do here - record a checkpoint, ask for a tidy,
/// split. Everything that reads or writes a file is awaited off the UI thread.
/// </summary>
public sealed class LineageSectionViewModel : ObservableObject
{
    private readonly LineageService _lineage;
    private readonly SplitService _split;
    private readonly LineageBook _book;
    private readonly IRefreshRequests _refresh;
    private readonly Func<IReadOnlyList<LiveSession>> _live;
    private readonly Action<string> _openCard;
    private volatile string? _cardKey;
    private string _summary = string.Empty;
    private string _checkpointName = string.Empty;
    private string _message = string.Empty;
    private string _error = string.Empty;
    private bool _hasSession;
    private bool _isSplitting;
    private bool _isBusy;

    public LineageSectionViewModel(
        LineageService lineage,
        SplitService split,
        LineageBook book,
        IRefreshRequests refresh,
        Func<IReadOnlyList<LiveSession>> live,
        Action<string> openCard)
    {
        _lineage = lineage;
        _split = split;
        _book = book;
        _refresh = refresh;
        _live = live;
        _openCard = openCard;

        RecordCheckpointCommand = new AsyncCommand(RecordCheckpointAsync, () => HasSession && !IsBusy && CheckpointName.Trim().Length > 0);
        AskForTidyCommand = new AsyncCommand(AskForTidyAsync, () => HasSession && !IsBusy);
        OpenSplitCommand = new AsyncCommand(OpenSplitAsync, () => HasSession && !IsBusy && !IsSplitting);
        StartSplitCommand = new AsyncCommand(StartSplitAsync,
            () => IsSplitting && !IsBusy && SplitRows.Count > 0
                  && SplitRows.All(row => !string.IsNullOrWhiteSpace(row.Title) && !string.IsNullOrWhiteSpace(row.Role)));
        CancelSplitCommand = new RelayCommand(_ => IsSplitting = false, _ => IsSplitting && !IsBusy);
        AddSplitRowCommand = new RelayCommand(_ => SplitRows.Add(new SplitRowViewModel()), _ => IsSplitting && !IsBusy);
        RemoveSplitRowCommand = new RelayCommand(row => SplitRows.Remove((SplitRowViewModel)row!),
            row => row is SplitRowViewModel && IsSplitting && !IsBusy && SplitRows.Count > 1);
        TellForksCommand = new RelayCommand(row => _ = TellForksAsync((CheckpointRow)row!), row => row is CheckpointRow { CanTell: true } && !IsBusy);
        OpenCardCommand = new RelayCommand(row => _openCard(((RelationRow)row!).Key), row => row is RelationRow { IsGone: false });
    }

    /// <summary>The card on show, or null. Written on the UI thread, read by the refresh participant.</summary>
    public string? CardKey => _cardKey;

    public ObservableCollection<object> Parent { get; } = [];

    public ObservableCollection<object> Children { get; } = [];

    public ObservableCollection<object> Checkpoints { get; } = [];

    public ObservableCollection<SplitRowViewModel> SplitRows { get; } = [];

    /// <summary>Facts the owner has in front of them while filling in the split form.</summary>
    public ObservableCollection<string> SplitNotes { get; } = [];

    /// <summary>What became of each child of the last split, as each settled.</summary>
    public ObservableCollection<string> SplitResults { get; } = [];

    public AsyncCommand RecordCheckpointCommand { get; }

    public AsyncCommand AskForTidyCommand { get; }

    public AsyncCommand OpenSplitCommand { get; }

    public AsyncCommand StartSplitCommand { get; }

    public ICommand CancelSplitCommand { get; }

    public ICommand AddSplitRowCommand { get; }

    public ICommand RemoveSplitRowCommand { get; }

    public ICommand TellForksCommand { get; }

    public ICommand OpenCardCommand { get; }

    public string Summary
    {
        get => _summary;
        private set
        {
            if (Set(ref _summary, value))
            {
                Raise(nameof(HasSummary));
            }
        }
    }

    public bool HasSummary => _summary.Length > 0;

    public bool HasSession
    {
        get => _hasSession;
        private set => Set(ref _hasSession, value);
    }

    public bool HasParent => Parent.Count > 0;

    public bool HasChildren => Children.Count > 0;

    public bool HasCheckpoints => Checkpoints.Count > 0;

    public bool HasNoCheckpoints => Checkpoints.Count == 0;

    public bool HasSplitResults => SplitResults.Count > 0;

    public string CheckpointName
    {
        get => _checkpointName;
        set => Set(ref _checkpointName, value);
    }

    public bool IsSplitting
    {
        get => _isSplitting;
        private set => Set(ref _isSplitting, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => Set(ref _isBusy, value);
    }

    public string Message
    {
        get => _message;
        private set
        {
            if (Set(ref _message, value))
            {
                Raise(nameof(HasMessage));
            }
        }
    }

    public bool HasMessage => _message.Length > 0;

    public string Error
    {
        get => _error;
        private set
        {
            if (Set(ref _error, value))
            {
                Raise(nameof(HasError));
            }
        }
    }

    public bool HasError => _error.Length > 0;

    /// <summary>Follows the drawer to another card. Call on the UI thread; reads nothing from disk.</summary>
    public void ShowCard(string? cardKey)
    {
        string? key = string.IsNullOrEmpty(cardKey) ? null : cardKey;

        if (string.Equals(key, _cardKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _cardKey = key;
        IsSplitting = false;
        SplitRows.Clear();
        SplitNotes.Clear();
        SplitResults.Clear();
        Raise(nameof(HasSplitResults));
        CheckpointName = string.Empty;
        Message = string.Empty;
        Error = string.Empty;
        Show(key, key is null ? LineageDrawerData.Empty : LineageDrawerData.From(key, _book, _live(), _lineage.Settings.ContextWindowTokens));
    }

    /// <summary>Shows a card's lineage, unless the drawer has moved to another card since it was gathered.</summary>
    public void Show(string? cardKey, LineageDrawerData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (!string.Equals(cardKey, _cardKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Summary = data.Summary;
        HasSession = data.HasSession;
        InPlace.Update(Parent, data.Parent);
        InPlace.Update(Children, data.Children);
        InPlace.Update(Checkpoints, data.Checkpoints);
        Raise(nameof(HasParent));
        Raise(nameof(HasChildren));
        Raise(nameof(HasCheckpoints));
        Raise(nameof(HasNoCheckpoints));
    }

    public Task RecordCheckpointAsync() => RunAsync("record a checkpoint", async key =>
    {
        LineageOutcome outcome = await Task.Run(() => _lineage.RecordCheckpointAsync(key, CheckpointName, CancellationToken.None)).ConfigureAwait(true);

        if (outcome.Done)
        {
            CheckpointName = string.Empty;
        }

        return outcome;
    });

    public Task AskForTidyAsync() => RunAsync("ask for a tidy",
        key => Task.Run(() => _lineage.AskForTidyAsync(key, CancellationToken.None)));

    public Task TellForksAsync(CheckpointRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return RunAsync("tell the forks", key => Task.Run(() => _lineage.TellForksAsync(key, row.Id, CancellationToken.None)));
    }

    public Task OpenSplitAsync() => RunAsync("open the split form", async key =>
    {
        SplitReadiness readiness = await _split.ReadinessAsync(key, _live(), CancellationToken.None).ConfigureAwait(true);

        if (readiness.Refusal is { } refusal)
        {
            return LineageOutcome.Refused(refusal);
        }

        SplitNotes.Clear();

        foreach (string note in readiness.Notes)
        {
            SplitNotes.Add(note);
        }

        SplitRows.Clear();
        SplitRows.Add(new SplitRowViewModel());
        SplitRows.Add(new SplitRowViewModel());
        SplitResults.Clear();
        Raise(nameof(HasSplitResults));
        IsSplitting = true;

        return LineageOutcome.Ok(string.Empty);
    });

    public Task StartSplitAsync() => RunAsync("split this card", async key =>
    {
        List<SplitChild> children = [.. SplitRows.Select(row => new SplitChild(row.Title.Trim(), row.Role.Trim()))];

        SplitResults.Clear();
        Raise(nameof(HasSplitResults));

        Progress<SplitChildOutcome> progress = new(settled =>
        {
            SplitResults.Add(settled.Describe());
            Raise(nameof(HasSplitResults));
            _refresh.Request($"fork {settled.CardKey} settled");
        });

        SplitOutcome outcome = await Task.Run(() => _split.SplitAsync(key, children, progress, CancellationToken.None)).ConfigureAwait(true);

        if (outcome.Refusal is { } refusal)
        {
            return LineageOutcome.Refused(refusal);
        }

        IsSplitting = false;

        int started = outcome.Children.Count(child => child.State == ForkState.Started);

        return started == outcome.Children.Count
            ? LineageOutcome.Ok($"Started {(started == 1 ? "1 fork" : $"{started} forks")}.")
            : LineageOutcome.Refused($"{started} of {outcome.Children.Count} forks started. Each card that did not is marked with the reason.");
    });

    private async Task RunAsync(string what, Func<string, Task<LineageOutcome>> work)
    {
        if (_cardKey is not { } key || IsBusy)
        {
            return;
        }

        IsBusy = true;
        Message = string.Empty;
        Error = string.Empty;

        try
        {
            LineageOutcome outcome = await work(key).ConfigureAwait(true);

            if (outcome.Done)
            {
                Message = outcome.Text;
            }
            else
            {
                Error = outcome.Text;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            TheseusLog.Error(exception, "Could not {What} for {Card}", what, key);
            Error = $"Could not {what}: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
            CommandManager.InvalidateRequerySuggested();
        }

        _refresh.Request($"lineage: {what}");

        if (string.Equals(key, _cardKey, StringComparison.OrdinalIgnoreCase))
        {
            Show(key, LineageDrawerData.From(key, _book, _live(), _lineage.Settings.ContextWindowTokens));
        }
    }
}
