using System.Collections.ObjectModel;
using System.Windows.Input;
using Theseus.App.Features.Stream;
using Theseus.App.ViewModels;
using Theseus.Core.Diagnostics;
using Theseus.Core.Review;

namespace Theseus.App.Features.Review;

/// <summary>One board thread in the drawer, whole. Equal when everything shown is equal.</summary>
public sealed record BoardThreadItem(string ThreadId, string Heading, string State, bool NeedsAttention, IReadOnlyList<DiffCommentItem> Comments)
{
    public bool Equals(BoardThreadItem? other) =>
        other is not null
        && ThreadId == other.ThreadId
        && Heading == other.Heading
        && State == other.State
        && NeedsAttention == other.NeedsAttention
        && Comments.SequenceEqual(other.Comments);

    public override int GetHashCode() => HashCode.Combine(ThreadId, State, Comments.Count);

    public static IReadOnlyList<object> From(BoardCardView view, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(zone);

        return
        [
            .. view.Threads.Select(thread => new BoardThreadItem(
                thread.Id,
                DiffThreadViewModel.HeadingOf(thread),
                DiffThreadViewModel.StateOf(thread),
                thread.Delivery == BoardDelivery.NotSent || thread.Unread > 0,
                DiffThreadViewModel.CommentItems(thread, zone))),
        ];
    }
}

/// <param name="CanReview">Whether the card has something to diff.</param>
/// <param name="Reason">Why it has not, when it has not.</param>
public sealed record BoardDrawerState(IReadOnlyList<object> Items, bool CanReview, string Reason, int NotSent);

/// <summary>
/// The board's own part of the drawer's Review section: the way into the "Review changes" window,
/// and the threads the owner made on the board for the card on show, beside the host's threads.
/// </summary>
public sealed class BoardReviewSectionViewModel : ObservableObject
{
    private static readonly BoardDrawerState Unknown = new([], true, string.Empty, 0);

    private readonly DetailDrawerViewModel _drawer;
    private readonly Func<string, CancellationToken, Task<string>> _sendAll;
    private IReadOnlyDictionary<string, BoardDrawerState> _byCard = new Dictionary<string, BoardDrawerState>();
    private BoardDrawerState _state = Unknown;
    private string _status = string.Empty;

    /// <param name="open">Opens the window for a card, by key.</param>
    /// <param name="sendAll">Sends a card's unsent comments as one message. Returns what to tell the owner.</param>
    /// <param name="cardChanged">Told when another card comes on show, so its state can be read.</param>
    public BoardReviewSectionViewModel(
        DetailDrawerViewModel drawer, Action<string> open, Func<string, CancellationToken, Task<string>> sendAll, Action? cardChanged = null)
    {
        ArgumentNullException.ThrowIfNull(drawer);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(sendAll);

        _drawer = drawer;
        _sendAll = sendAll;
        OpenCommand = new RelayCommand(_ => open(_drawer.Key), _ => CanReview && _drawer.Key.Length > 0);
        SendAllCommand = new AsyncCommand(() => SendAllAsync(CancellationToken.None), () => _state.NotSent > 0);

        drawer.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName == nameof(DetailDrawerViewModel.Key))
            {
                Status = string.Empty;
                Sync();
                cardChanged?.Invoke();
            }
        };
    }

    public ObservableCollection<object> Items { get; } = [];

    public ICommand OpenCommand { get; }

    public ICommand SendAllCommand { get; }

    public bool CanReview => _state.CanReview;

    /// <summary>Why the card's changes cannot be reviewed, when they cannot.</summary>
    public string Reason => _state.Reason;

    public bool HasReason => _state.Reason.Length > 0;

    public bool HasUnsent => _state.NotSent > 0;

    public string SendAllLabel => _state.NotSent == 1 ? "Send 1 comment" : $"Send {_state.NotSent} comments";

    public string Status
    {
        get => _status;
        private set
        {
            if (Set(ref _status, value))
            {
                Raise(nameof(HasStatus));
            }
        }
    }

    public bool HasStatus => _status.Length > 0;

    /// <summary>Takes what every card shows, by card key. Call on the UI thread.</summary>
    public void Show(IReadOnlyDictionary<string, BoardDrawerState> byCard)
    {
        ArgumentNullException.ThrowIfNull(byCard);

        _byCard = byCard;
        Sync();
    }

    public async Task SendAllAsync(CancellationToken cancellationToken)
    {
        string card = _drawer.Key;

        if (card.Length == 0)
        {
            return;
        }

        try
        {
            Status = await Task.Run(() => _sendAll(card, cancellationToken), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            TheseusLog.Error(exception, "Could not send the board review comments of {Card}", card);
            Status = $"Could not send: {exception.Message}";
        }
    }

    private void Sync()
    {
        BoardDrawerState state = _byCard.TryGetValue(_drawer.Key, out BoardDrawerState? found) ? found : Unknown;

        if (state != _state)
        {
            _state = state;
            Raise(nameof(CanReview));
            Raise(nameof(Reason));
            Raise(nameof(HasReason));
            Raise(nameof(HasUnsent));
            Raise(nameof(SendAllLabel));
            CommandManager.InvalidateRequerySuggested();
        }

        InPlace.Update(Items, state.Items);
    }
}
