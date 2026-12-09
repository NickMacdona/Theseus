using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using Theseus.App.ViewModels;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Refresh;
using Theseus.Core.Streams;

namespace Theseus.App.Features.Stream;

/// <summary>
/// The drawer's Stream section for the card on show: its branch, the clones to tick, each worktree's
/// state, and the removal checklist. Everything that touches git or disk is awaited off the UI thread.
/// </summary>
public sealed class StreamSectionViewModel : ObservableObject
{
    private readonly StreamService _service;
    private readonly Func<string> _cardKey;
    private readonly IRefreshRequests _refresh;
    private string _key = string.Empty;
    private string _branch = string.Empty;
    private bool _isBranchEditable = true;
    private string _error = string.Empty;
    private string _message = string.Empty;
    private bool _isRemoving;
    private int _load;

    public StreamSectionViewModel(StreamService service, INotifyPropertyChanged drawer, Func<string> cardKey, IRefreshRequests refresh)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(drawer);

        _service = service;
        _cardKey = cardKey;
        _refresh = refresh;

        SaveCommand = new AsyncCommand(SaveAsync, () => _key.Length > 0 && Repos.Any(repo => repo.IsChosen));
        ShowRemovalCommand = new AsyncCommand(ShowRemovalAsync, () => _key.Length > 0 && _service.Book.Stream(_key) is { Repos.Count: > 0 });
        RemoveCommand = new AsyncCommand(RemoveAsync, () => Removals.Any(row => row.IsTicked));
        CancelRemovalCommand = new AsyncCommand(() =>
        {
            IsRemoving = false;

            return Task.CompletedTask;
        });

        drawer.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == "Key")
            {
                Reload();
            }
        };
    }

    public ObservableCollection<StreamRepoRow> Repos { get; } = [];

    public ObservableCollection<RemovalRow> Removals { get; } = [];

    public AsyncCommand SaveCommand { get; }

    public AsyncCommand ShowRemovalCommand { get; }

    public AsyncCommand RemoveCommand { get; }

    public ICommand CancelRemovalCommand { get; }

    public string Branch
    {
        get => _branch;
        set => Set(ref _branch, value);
    }

    /// <summary>Editable until the first worktree exists; then the branch is fixed.</summary>
    public bool IsBranchEditable
    {
        get => _isBranchEditable;
        private set
        {
            if (Set(ref _isBranchEditable, value))
            {
                Raise(nameof(IsBranchReadOnly));
            }
        }
    }

    public bool IsBranchReadOnly => !IsBranchEditable;

    public string Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    public bool IsRemoving
    {
        get => _isRemoving;
        private set => Set(ref _isRemoving, value);
    }

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        int load = ++_load;
        string key = _cardKey();

        _key = key;
        IsRemoving = false;
        Removals.Clear();
        Error = string.Empty;
        Message = string.Empty;
        Repos.Clear();

        if (key.Length == 0)
        {
            return;
        }

        try
        {
            IReadOnlyList<CloneInfo> clones = await _service.ClonesAsync(cancellationToken).ConfigureAwait(true);
            CardStream? stream = _service.Book.Stream(key);
            IReadOnlyList<WorktreeState> states = stream is null
                ? []
                : await _service.ReadStatesAsync(stream.Repos.Select(repo => repo.Worktree), cancellationToken).ConfigureAwait(true);

            if (load != _load)
            {
                return;
            }

            Branch = stream?.Branch ?? _service.SuggestedBranch(key);
            IsBranchEditable = !states.Any(state => state.Exists);

            foreach (CloneInfo clone in clones)
            {
                StreamRepo? chosen = stream?.Repos.FirstOrDefault(repo => string.Equals(repo.Name, clone.Name, StringComparison.OrdinalIgnoreCase));
                WorktreeState? state = chosen is null ? null : states.FirstOrDefault(candidate => StreamPaths.Same(candidate.Path, chosen.Worktree));

                Repos.Add(new StreamRepoRow(clone.Name, chosen is not null, state is not { Exists: true }, state?.Describe() ?? string.Empty));
            }

            Error = _service.Book.Problem(key) ?? string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CardDataException or GitNotFoundException)
        {
            if (load == _load)
            {
                Error = exception.Message;
            }
        }
    }

    private async void Reload() => await LoadAsync(CancellationToken.None).ConfigureAwait(true);

    private async Task SaveAsync()
    {
        string key = _key;
        Error = string.Empty;
        Message = "Making worktrees...";

        if (_service.Book.Card(key) is not { } card)
        {
            Error = $"{key} is not on the board yet. Wait for the board to refresh, then try again.";
            Message = string.Empty;

            return;
        }

        string message = string.Empty;
        string error;

        try
        {
            PrepareOutcome outcome = await Task.Run(() => _service.SaveAsync(card, Branch,
                [.. Repos.Where(repo => repo.IsChosen).Select(repo => repo.Name)], CancellationToken.None)).ConfigureAwait(true);

            message = outcome.Succeeded ? $"{outcome.Ready.Count} worktree(s) ready on {Branch}." : string.Empty;
            error = string.Join(Environment.NewLine, outcome.Problems);
        }
        catch (Exception exception) when (exception is StreamRefusedException or CardDataException or IOException
                                              or UnauthorizedAccessException or GitNotFoundException or GitCommandException or GitTimeoutException)
        {
            error = exception.Message;
        }

        _refresh.Request("stream saved");
        await LoadAsync(CancellationToken.None).ConfigureAwait(true);
        Message = message;
        Error = error;
    }

    private async Task ShowRemovalAsync()
    {
        Error = string.Empty;
        Removals.Clear();

        IReadOnlyList<RemovalCandidate> candidates = await Task.Run(() => _service.RemovalCandidatesAsync(_key, CancellationToken.None))
            .ConfigureAwait(true);

        foreach (RemovalCandidate candidate in candidates)
        {
            Removals.Add(new RemovalRow(candidate, null));
        }

        IsRemoving = true;
    }

    private async Task RemoveAsync()
    {
        string key = _key;
        List<string> ticked = [.. Removals.Where(row => row.IsTicked).Select(row => row.Candidate.Worktree)];

        try
        {
            RemovalOutcome outcome = await Task.Run(() => _service.RemoveAsync(key, ticked, CancellationToken.None)).ConfigureAwait(true);

            await LoadAsync(CancellationToken.None).ConfigureAwait(true);
            Message = outcome.Removed.Count == 0 ? string.Empty : $"Removed {outcome.Removed.Count} worktree(s). Their branches were kept.";
            Error = string.Join(Environment.NewLine, outcome.Kept);
        }
        catch (Exception exception) when (exception is CardDataException or IOException or UnauthorizedAccessException or GitNotFoundException)
        {
            Error = exception.Message;
        }

        _refresh.Request("stream worktrees removed");
    }
}
