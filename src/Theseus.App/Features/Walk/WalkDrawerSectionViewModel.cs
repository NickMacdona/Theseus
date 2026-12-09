using System.Collections.ObjectModel;
using System.Diagnostics;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Diagnostics;
using Theseus.Core.Locks;
using Theseus.Core.Refresh;
using Theseus.Core.Walk;

namespace Theseus.App.Features.Walk;

/// <summary>
/// The drawer's stage section for the card on show: the stage it is in, that stage's locks with an
/// action to claim the ones not held, the current pass's cases, and the past passes.
/// </summary>
public sealed class WalkDrawerSectionViewModel : ObservableObject
{
    private readonly WalkService _service;
    private readonly Func<string, LockCard?> _card;
    private readonly IRefreshRequests _refresh;
    private readonly ISystemClock _clock;
    private readonly TimeZoneInfo _zone;
    private volatile string? _cardKey;
    private string _heading = string.Empty;
    private string _firstSight = string.Empty;
    private string _outcome = string.Empty;
    private string _failure = string.Empty;
    private bool _locksNotHeld;
    private bool _busy;

    /// <param name="card">The card of a key as a lock names it, or null when there is no such card.</param>
    public WalkDrawerSectionViewModel(
        WalkService service, Func<string, LockCard?> card, IRefreshRequests refresh, ISystemClock clock, TimeZoneInfo zone)
    {
        _service = service;
        _card = card;
        _refresh = refresh;
        _clock = clock;
        _zone = zone;
        ClaimCommand = new WalkCommand(_ => ClaimAsync(), _ => _locksNotHeld && !_busy && _cardKey is not null);
        OpenEvidenceCommand = new RelayCommand(parameter => Open(parameter as string), parameter => parameter is string { Length: > 0 });
    }

    /// <summary>The card on show, or null. Written on the UI thread, read by the refresh participant.</summary>
    public string? CardKey => _cardKey;

    public WalkCommand ClaimCommand { get; }

    public RelayCommand OpenEvidenceCommand { get; }

    public ObservableCollection<object> Locks { get; } = [];

    public ObservableCollection<object> Cases { get; } = [];

    public ObservableCollection<object> Past { get; } = [];

    /// <summary>The stage the card is in, or empty when it is in none.</summary>
    public string Heading
    {
        get => _heading;
        private set
        {
            if (Set(ref _heading, value))
            {
                Raise(nameof(IsInStage));
                Raise(nameof(IsEmpty));
            }
        }
    }

    public bool IsInStage => _heading.Length > 0;

    public string FirstSight
    {
        get => _firstSight;
        private set
        {
            if (Set(ref _firstSight, value))
            {
                Raise(nameof(HasFirstSight));
            }
        }
    }

    public bool HasFirstSight => _firstSight.Length > 0;

    public bool CanClaim => _locksNotHeld;

    public bool HasLocks => Locks.Count > 0;

    public bool HasCases => Cases.Count > 0;

    public bool HasNoCases => IsInStage && Cases.Count == 0;

    public bool HasPast => Past.Count > 0;

    public bool IsEmpty => !IsInStage && Past.Count == 0;

    /// <summary>What the last claim did.</summary>
    public string Outcome
    {
        get => _outcome;
        private set
        {
            if (Set(ref _outcome, value))
            {
                Raise(nameof(HasOutcome));
            }
        }
    }

    public bool HasOutcome => _outcome.Length > 0;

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

    /// <summary>Follows the drawer to another card and loads its stage state. Call on the UI thread.</summary>
    public async Task ShowCardAsync(string? cardKey, CancellationToken cancellationToken)
    {
        _cardKey = string.IsNullOrEmpty(cardKey) ? null : cardKey;
        Outcome = string.Empty;

        if (_cardKey is not { } key)
        {
            Show(null, null);

            return;
        }

        try
        {
            WalkView view = await Task.Run(() => _service.ViewAsync(key, cancellationToken), cancellationToken);
            Show(key, view);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            TheseusLog.Error(exception, "Could not read the stage state of {Card}", key);
            Failure = $"Could not read this card's stage state: {exception.Message}";
        }
    }

    /// <summary>Shows a card's stage state, unless the drawer has moved to another card since it was read.</summary>
    public void Show(string? cardKey, WalkView? view)
    {
        if (!string.Equals(cardKey, _cardKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        DateTimeOffset now = _clock.UtcNow;

        Failure = string.Empty;
        Heading = view?.Entry?.Stage ?? string.Empty;
        FirstSight = view?.Entry is { FirstSight: true } && view.LocksNotHeld
            ? "The card was already in this stage when the board first saw it, so its locks were not claimed."
            : string.Empty;
        _locksNotHeld = view?.LocksNotHeld ?? false;
        InPlace.Update(Locks, view is null ? [] : [.. view.Locks.Select(WalkLockRow.From)]);
        InPlace.Update(Cases, view?.Current is { } pass ? [.. pass.Cases.Select(item => WalkCaseRow.From(item, now, _zone))] : []);
        InPlace.Update(Past, view is null ? [] : [.. view.Past.Reverse().Select(item => WalkPastPassRow.From(item, now, _zone))]);
        Raise(nameof(CanClaim));
        Raise(nameof(HasLocks));
        Raise(nameof(HasCases));
        Raise(nameof(HasNoCases));
        Raise(nameof(HasPast));
        Raise(nameof(IsEmpty));
        ClaimCommand.RaiseCanExecuteChanged();
    }

    private async Task ClaimAsync()
    {
        if (_cardKey is not { } key || _card(key) is not { } card)
        {
            return;
        }

        _busy = true;
        ClaimCommand.RaiseCanExecuteChanged();

        try
        {
            string text = await Task.Run(() => _service.ClaimStageLocksAsync(card, CancellationToken.None));
            await ShowCardAsync(key, CancellationToken.None);
            Outcome = text;
            _refresh.Request("stage locks claimed");
        }
        catch (Exception exception)
        {
            TheseusLog.Error(exception, "Could not claim the stage locks of {Card}", key);
            Failure = $"Could not claim the stage locks: {exception.Message}";
        }
        finally
        {
            _busy = false;
            ClaimCommand.RaiseCanExecuteChanged();
        }
    }

    private void Open(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or System.IO.FileNotFoundException)
        {
            TheseusLog.Warning("Could not open the evidence file {Path}: {Reason}", path, exception.Message);
            Failure = $"Could not open {path}: {exception.Message}";
        }
    }
}
