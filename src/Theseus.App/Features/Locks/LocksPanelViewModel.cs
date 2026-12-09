using System.Collections.ObjectModel;
using System.Windows.Input;
using Theseus.App.ViewModels;
using Theseus.Core.Diagnostics;
using Theseus.Core.Locks;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Locks;

/// <summary>A card badge for the locks a card holds, or waits for. A record, so an unchanged badge is not redrawn.</summary>
public sealed record LockBadge(string Text, bool IsHolder);

/// <summary>A card the owner can hand a lock to.</summary>
public sealed record LockCandidate(string Key, string Title, string Label);

/// <summary>One lock as the panel shows it, gathered off the UI thread.</summary>
/// <param name="HolderRunning">Whether the holding card has a live session.</param>
public sealed record LockView(LockState State, bool HolderRunning, string HolderText, IReadOnlyList<string> Waiting, IReadOnlyList<LockCandidate> Candidates);

/// <summary>A command whose work is asynchronous and whose enabled state its owner raises explicitly.</summary>
public sealed class LockCommand(Func<object?, Task> execute, Func<object?, bool> canExecute) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => canExecute(parameter);

    public void Execute(object? parameter) => _ = ExecuteAsync(parameter);

    /// <summary>Runs the work if it may run now. Failures are the work's own to show; it must not throw.</summary>
    public Task ExecuteAsync(object? parameter) => CanExecute(parameter) ? execute(parameter) : Task.CompletedTask;

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>Every lock the pack defines, who holds it, who waits for it, and what the owner can do about it.</summary>
public sealed class LocksPanelViewModel : ObservableObject
{
    private readonly ILocks _locks;
    private readonly IRefreshRequests _refresh;
    private string _problem = string.Empty;

    public LocksPanelViewModel(ILocks locks, IRefreshRequests refresh)
    {
        _locks = locks;
        _refresh = refresh;
    }

    public ObservableCollection<LockRowViewModel> Locks { get; } = [];

    /// <summary>Why the guard or the lock state is not working; empty when both are.</summary>
    public string Problem
    {
        get => _problem;
        private set
        {
            if (Set(ref _problem, value))
            {
                Raise(nameof(HasProblem));
            }
        }
    }

    public bool HasProblem => _problem.Length > 0;

    /// <summary>Brings the rows into line with the locks, in the pack's order, changing rows in place. Call on the UI thread.</summary>
    public void Show(IReadOnlyList<LockView> locks, string problem)
    {
        ArgumentNullException.ThrowIfNull(locks);

        Problem = problem;

        for (int index = Locks.Count - 1; index >= 0; index--)
        {
            if (!locks.Any(view => view.State.Name == Locks[index].Name))
            {
                Locks.RemoveAt(index);
            }
        }

        for (int index = 0; index < locks.Count; index++)
        {
            LockView view = locks[index];
            int current = IndexOf(view.State.Name);

            if (current < 0)
            {
                Locks.Insert(index, new LockRowViewModel(view.State.Name, _locks, _refresh));
                current = index;
            }
            else if (current != index)
            {
                Locks.Move(current, index);
            }

            Locks[index].Update(view);
        }
    }

    private int IndexOf(string name)
    {
        for (int index = 0; index < Locks.Count; index++)
        {
            if (Locks[index].Name == name)
            {
                return index;
            }
        }

        return -1;
    }
}

/// <summary>One lock in the panel. Kept by identity across refreshes, so a confirmation or a choice in progress survives one.</summary>
public sealed class LockRowViewModel : ObservableObject
{
    private readonly ILocks _locks;
    private readonly IRefreshRequests _refresh;
    private string _holderText = string.Empty;
    private bool _isHeld;
    private bool _holderNotRunning;
    private IReadOnlyList<string> _waiting = [];
    private IReadOnlyList<LockCandidate> _candidates = [];
    private LockCandidate? _selectedCandidate;
    private bool _isConfirmingRelease;
    private bool _isBusy;
    private string _failure = string.Empty;

    public LockRowViewModel(string name, ILocks locks, IRefreshRequests refresh)
    {
        Name = name;
        _locks = locks;
        _refresh = refresh;

        ReleaseCommand = new LockCommand(_ =>
        {
            IsConfirmingRelease = true;

            return Task.CompletedTask;
        }, _ => !_isBusy && _isHeld && !_isConfirmingRelease);
        ConfirmReleaseCommand = new LockCommand(
            _ => RunAsync("release", () => _locks.ReleaseByOwnerAsync(Name, CancellationToken.None)),
            _ => !_isBusy && _isConfirmingRelease);
        CancelReleaseCommand = new LockCommand(_ =>
        {
            IsConfirmingRelease = false;

            return Task.CompletedTask;
        }, _ => !_isBusy && _isConfirmingRelease);
        HandOverCommand = new LockCommand(
            _ => RunAsync("hand over", () => _locks.HandOverAsync(Name, new LockCard(_selectedCandidate!.Key, _selectedCandidate.Title), CancellationToken.None)),
            _ => !_isBusy && _selectedCandidate is not null);
    }

    public string Name { get; }

    public LockCommand ReleaseCommand { get; }

    public LockCommand ConfirmReleaseCommand { get; }

    public LockCommand CancelReleaseCommand { get; }

    public LockCommand HandOverCommand { get; }

    public string HolderText
    {
        get => _holderText;
        private set => Set(ref _holderText, value);
    }

    public bool IsHeld
    {
        get => _isHeld;
        private set
        {
            if (Set(ref _isHeld, value))
            {
                RaiseCommands();
            }
        }
    }

    /// <summary>The holding card has no live session, so nothing is using the lock and nothing will release it.</summary>
    public bool HolderNotRunning
    {
        get => _holderNotRunning;
        private set => Set(ref _holderNotRunning, value);
    }

    public IReadOnlyList<string> Waiting
    {
        get => _waiting;
        private set
        {
            if (!_waiting.SequenceEqual(value) && Set(ref _waiting, value))
            {
                Raise(nameof(HasWaiting));
            }
        }
    }

    public bool HasWaiting => _waiting.Count > 0;

    public IReadOnlyList<LockCandidate> Candidates
    {
        get => _candidates;
        private set
        {
            if (_candidates.SequenceEqual(value))
            {
                return;
            }

            string? selected = _selectedCandidate?.Key;
            Set(ref _candidates, value);
            SelectedCandidate = value.FirstOrDefault(candidate => candidate.Key == selected);
        }
    }

    public LockCandidate? SelectedCandidate
    {
        get => _selectedCandidate;
        set
        {
            if (Set(ref _selectedCandidate, value))
            {
                HandOverCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>The owner asked to release; the release happens only once confirmed here.</summary>
    public bool IsConfirmingRelease
    {
        get => _isConfirmingRelease;
        private set
        {
            if (Set(ref _isConfirmingRelease, value))
            {
                Raise(nameof(ReleaseQuestion));
                RaiseCommands();
            }
        }
    }

    public string ReleaseQuestion => $"Release {Name}? The card holding it may be using it now.";

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                Raise(nameof(CanEdit));
                RaiseCommands();
            }
        }
    }

    public bool CanEdit => !_isBusy;

    public string Failure
    {
        get => _failure;
        private set
        {
            if (Set(ref _failure, value))
            {
                Raise(nameof(HasFailure));
            }
        }
    }

    public bool HasFailure => _failure.Length > 0;

    public void Update(LockView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        HolderText = view.HolderText;
        IsHeld = view.State.Holder is not null;
        HolderNotRunning = view.State.Holder is not null && !view.HolderRunning;
        Waiting = view.Waiting;
        Candidates = view.Candidates;

        if (!IsHeld)
        {
            IsConfirmingRelease = false;
        }
    }

    private async Task RunAsync(string what, Func<Task<LockOutcome>> action)
    {
        IsBusy = true;
        Failure = string.Empty;

        try
        {
            LockOutcome outcome = await action();

            if (outcome.Succeeded)
            {
                IsConfirmingRelease = false;
                SelectedCandidate = null;
            }
            else
            {
                Failure = outcome.Refusal!;
            }
        }
        catch (Exception exception)
        {
            // The window's edge: the failure is shown beside the button that caused it, not thrown into the dispatcher.
            TheseusLog.Error(exception, "Could not {Action} lock {Lock}", what, Name);
            Failure = $"Could not {what} lock {Name}: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
            _refresh.Request($"lock {Name} was acted on");
        }
    }

    private void RaiseCommands()
    {
        ReleaseCommand.RaiseCanExecuteChanged();
        ConfirmReleaseCommand.RaiseCanExecuteChanged();
        CancelReleaseCommand.RaiseCanExecuteChanged();
        HandOverCommand.RaiseCanExecuteChanged();
    }
}
