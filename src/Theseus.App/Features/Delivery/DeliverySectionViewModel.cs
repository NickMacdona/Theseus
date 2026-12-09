using System.Collections.ObjectModel;
using System.Windows.Input;
using Theseus.App.ViewModels;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Delivery;

/// <summary>The drawer's "Delivery" section: what has been sent to the card on show, of every kind, and where each message got to.</summary>
internal sealed class DeliverySectionViewModel : ObservableObject
{
    private readonly IDeliveryActions _actions;
    private readonly DeliveryLedger _ledger;
    private readonly IRefreshRequests _refresh;
    private readonly Func<DateTimeOffset> _now;
    private IReadOnlyList<DeliveryRow> _shown = [];
    private DeliverNowDecision? _decision;
    private volatile string? _key;
    private string _status = string.Empty;
    private bool _isBusy;

    public DeliverySectionViewModel(IDeliveryActions actions, DeliveryLedger ledger, IRefreshRequests refresh, Func<DateTimeOffset> now)
    {
        _actions = actions;
        _ledger = ledger;
        _refresh = refresh;
        _now = now;

        DeliverNowCommand = new RelayCommand(async _ => await DeliverNowAsync(), _ => !_isBusy && (_decision?.CanDeliver ?? false));
        WithdrawCommand = new RelayCommand(async row => await WithdrawAsync((DeliveryRowViewModel)row!),
            row => !_isBusy && row is DeliveryRowViewModel { IsQueued: true });
    }

    /// <summary>The card on show, read by the refresh off the UI thread.</summary>
    public string? ShownKey => _key;

    public ObservableCollection<DeliveryRowViewModel> Rows { get; } = [];

    public RelayCommand DeliverNowCommand { get; }

    public RelayCommand WithdrawCommand { get; }

    public bool HasRows => Rows.Count > 0;

    public string Summary => Rows.Count == 0
        ? "Nothing has been sent to this card recently."
        : $"The {Rows.Count} most recent message(s), newest first; at most {DeliveryLedger.Limit} are listed.";

    /// <summary>Why "Deliver now" can or cannot be used for this card's session.</summary>
    public string DeliverNowReason => _decision?.Reason ?? string.Empty;

    /// <summary>The outcome of the last action, or why the list could not be read.</summary>
    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>Switches to another card and reads its messages at once, off the UI thread.</summary>
    public async Task ShowAsync(string key)
    {
        Select(key);

        if (_key is not null)
        {
            await ReloadAsync(key);
        }
    }

    /// <summary>Switches to another card, showing nothing until a read for it is applied.</summary>
    public void Select(string key)
    {
        _key = NullIfEmpty(key);
        Status = string.Empty;
        Apply(key, [], null);
    }

    /// <summary>Shows what a read found, if that card is still the one on show. Call on the UI thread.</summary>
    public void Apply(string key, IReadOnlyList<DeliveryRow> rows, DeliverNowDecision? decision)
    {
        if (!string.Equals(NullIfEmpty(key), _key, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        decision ??= _key is null ? null : _actions.Decide(key);

        if (rows.SequenceEqual(_shown) && decision == _decision)
        {
            return;
        }

        _shown = rows;
        _decision = decision;
        Rows.Clear();

        foreach (DeliveryRow row in rows)
        {
            Rows.Add(new DeliveryRowViewModel(row, this));
        }

        Raise(nameof(HasRows));
        Raise(nameof(Summary));
        Raise(nameof(DeliverNowReason));
        CommandManager.InvalidateRequerySuggested();
    }

    public async Task ReloadAsync(string key)
    {
        try
        {
            IReadOnlyList<DeliveryRow> rows = await _ledger.ReadAsync(key, _now(), CancellationToken.None);
            Apply(key, rows, _actions.Decide(key));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Status = $"The messages for {key} could not be read: {exception.Message}";
        }
    }

    public async Task DeliverNowAsync()
    {
        if (_key is not { } key)
        {
            return;
        }

        IsBusy = true;

        try
        {
            Status = await _actions.DeliverNowAsync(key, CancellationToken.None);
            _refresh.Request($"the owner asked to deliver now to {key}");
            await ReloadAsync(key);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Status = $"Deliver now failed: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task WithdrawAsync(DeliveryRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (_key is not { } key)
        {
            return;
        }

        IsBusy = true;

        try
        {
            bool withdrawn = await _actions.WithdrawAsync(key, row.Row, CancellationToken.None);
            Status = withdrawn
                ? $"Withdrew \"{row.FirstLine}\"."
                : $"\"{row.FirstLine}\" could not be withdrawn: a session already took it, or it is gone.";
            _refresh.Request($"a message to {key} was withdrawn");
            await ReloadAsync(key);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Status = $"Withdraw failed: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string? NullIfEmpty(string? key) => string.IsNullOrEmpty(key) ? null : key;
}

internal sealed class DeliveryRowViewModel(DeliveryRow row, DeliverySectionViewModel section)
{
    public DeliveryRow Row => row;

    public string Kind => row.Kind;

    public string FirstLine => row.FirstLine;

    public string State => row.State.ToString();

    public string Detail => row.Detail;

    public bool IsQueued => row.State == MessageState.Queued;

    public string DeliverNowReason => section.DeliverNowReason;

    public ICommand DeliverNowCommand => section.DeliverNowCommand;

    public ICommand WithdrawCommand => section.WithdrawCommand;
}
