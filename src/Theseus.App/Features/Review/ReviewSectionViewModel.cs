using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using Theseus.App.ViewModels;
using Theseus.Core.Diagnostics;
using Theseus.Core.Events;
using Theseus.Core.Review;

namespace Theseus.App.Features.Review;

/// <summary>
/// A chip on a card whose watched pull requests have open review threads, or that has board threads
/// waiting on the owner. A record, so an unchanged chip is not redrawn.
/// </summary>
/// <param name="BoardNotSent">Comments the owner wrote on the board and has not sent to the session.</param>
/// <param name="BoardUnread">Replies from the session on board threads that the owner has not had on show.</param>
public sealed record ReviewBadge(int Open, bool OwnerWaiting, int BoardNotSent = 0, int BoardUnread = 0)
{
    public string Text => string.Join(", ", new[]
    {
        Open > 0 || OwnerWaiting || !HasBoard ? (Open == 1 ? "1 open thread" : $"{Open} open threads") + (OwnerWaiting ? ", your comment waiting" : string.Empty) : null,
        BoardNotSent == 0 ? null : BoardNotSent == 1 ? "1 board comment not sent" : $"{BoardNotSent} board comments not sent",
        BoardUnread == 0 ? null : BoardUnread == 1 ? "1 session reply not read" : $"{BoardUnread} session replies not read",
    }.OfType<string>());

    public string ToolTip => string.Join(" ", new[]
    {
        OwnerWaiting
            ? "A review comment of yours has not yet been handed to a session of this card."
            : Open > 0 || !HasBoard ? "Open review threads on the pull requests this card watches." : null,
        BoardNotSent > 0 ? "You wrote on a board thread and have not sent it to the session." : null,
        BoardUnread > 0 ? "The session replied on a board thread; open Review changes to read it." : null,
    }.OfType<string>());

    public bool HasBoard => BoardNotSent > 0 || BoardUnread > 0;
}

public sealed record ReviewPullRequestHeading(string Text);

public sealed record ReviewCommentItem(string Heading, string Text, string Delivery, bool IsWaiting);

/// <summary>One thread of the card on show, whole. Equal when everything shown is equal.</summary>
public sealed record ReviewThreadItem(string PullRequestUrl, int ThreadId, string Heading, bool IsOpen, IReadOnlyList<ReviewCommentItem> Comments)
{
    public bool Equals(ReviewThreadItem? other) =>
        other is not null
        && PullRequestUrl == other.PullRequestUrl
        && ThreadId == other.ThreadId
        && Heading == other.Heading
        && IsOpen == other.IsOpen
        && Comments.SequenceEqual(other.Comments);

    public override int GetHashCode() => HashCode.Combine(PullRequestUrl, ThreadId, Comments.Count);

    public static IReadOnlyList<object> From(IReadOnlyList<ReviewPullRequestView> pullRequests, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(pullRequests);
        ArgumentNullException.ThrowIfNull(zone);

        List<object> items = [];

        foreach (ReviewPullRequestView pullRequest in pullRequests)
        {
            items.Add(new ReviewPullRequestHeading($"Pull request {pullRequest.Id}: {pullRequest.Title}"));

            foreach (ReviewThreadView thread in pullRequest.Threads)
            {
                string where = (thread.File, thread.Line) switch
                {
                    ({ Length: > 0 } file, { } line) => $"{file} line {line}",
                    ({ Length: > 0 } file, null) => file,
                    _ => "the pull request",
                };
                string commit = string.IsNullOrEmpty(thread.Commit) ? string.Empty : $" at {Commits.Short(thread.Commit)}";

                items.Add(new ReviewThreadItem(pullRequest.Url, thread.ThreadId,
                    $"Thread {thread.ThreadId}, {ReviewText.Status(thread.Status)}: {where}{commit}",
                    thread.Status == PullRequestThreadStatus.Open,
                    [.. thread.Comments.Select(comment => new ReviewCommentItem(
                        $"{(comment.IsOwner ? $"{comment.Author} (owner)" : comment.Author)}, {Local(comment.AtUtc, zone)}",
                        comment.Text,
                        ReviewCommentView.Word(comment.Delivery, comment.OtherCard),
                        comment.Delivery == ReviewDelivery.Waiting))]));
            }
        }

        return items;
    }

    private static string Local(DateTimeOffset atUtc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(atUtc, zone).ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>
/// The drawer's Review section: the threads of the card on show, by pull request, open first, each
/// comment with where it stands for this card, and a way to send a thread to the card's session.
/// </summary>
public sealed class ReviewSectionViewModel : ObservableObject
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<object>> Nothing = new Dictionary<string, IReadOnlyList<object>>();

    private readonly DetailDrawerViewModel _drawer;
    private readonly Func<string, string, int, CancellationToken, Task<string>> _send;
    private IReadOnlyDictionary<string, IReadOnlyList<object>> _byCard = Nothing;
    private string _status = string.Empty;
    private bool _sending;

    /// <param name="send">Sends a thread to a card's session: card, pull request address, thread id. Returns what to tell the owner.</param>
    public ReviewSectionViewModel(DetailDrawerViewModel drawer, Func<string, string, int, CancellationToken, Task<string>> send)
    {
        ArgumentNullException.ThrowIfNull(drawer);
        ArgumentNullException.ThrowIfNull(send);

        _drawer = drawer;
        _send = send;
        SendCommand = new ThreadCommand(this);

        drawer.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName == nameof(DetailDrawerViewModel.Key))
            {
                Status = string.Empty;
                Sync();
            }
        };
    }

    public ObservableCollection<object> Items { get; } = [];

    /// <summary>The board's own part of the section: the way into the review of the card's changes, and its board threads. Null when that is off.</summary>
    public BoardReviewSectionViewModel? Board { get; init; }

    public bool IsEmpty => Items.Count == 0;

    public ICommand SendCommand { get; }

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
    public void Show(IReadOnlyDictionary<string, IReadOnlyList<object>> byCard)
    {
        ArgumentNullException.ThrowIfNull(byCard);

        _byCard = byCard;
        Sync();
    }

    /// <summary>Sends the thread to the card on show. Call on the UI thread; the sending runs off it.</summary>
    public async Task SendAsync(ReviewThreadItem thread, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(thread);

        string card = _drawer.Key;

        if (_sending || string.IsNullOrEmpty(card))
        {
            return;
        }

        _sending = true;

        try
        {
            Status = await Task.Run(() => _send(card, thread.PullRequestUrl, thread.ThreadId, cancellationToken), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            TheseusLog.Error(exception, "Could not send review thread {Thread} to {Card}", thread.ThreadId, card);
            Status = $"Could not send thread {thread.ThreadId}: {exception.Message}";
        }
        finally
        {
            _sending = false;
        }
    }

    private void Sync()
    {
        IReadOnlyList<object> wanted = _byCard.TryGetValue(_drawer.Key, out IReadOnlyList<object>? found) ? found : [];

        InPlace.Update(Items, wanted);
        Raise(nameof(IsEmpty));
    }

    private sealed class ThreadCommand(ReviewSectionViewModel section) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }

        public bool CanExecute(object? parameter) => parameter is ReviewThreadItem && !section._sending;

        public void Execute(object? parameter)
        {
            if (parameter is ReviewThreadItem thread)
            {
                _ = section.SendAsync(thread, CancellationToken.None);
            }
        }
    }
}
