using System.Collections.ObjectModel;
using Theseus.App.ViewModels;
using Theseus.Core.Diagnostics;
using Theseus.Core.Inbox;

namespace Theseus.App.Features.Inbox;

/// <summary>A chip on a card with open items. A record, so an unchanged count leaves the card untouched.</summary>
public sealed record InboxBadge(int Count)
{
    public string Text => $"{Count} waiting on you";
}

/// <summary>One item of the card on show in the drawer, whole. A record, so an unchanged item is not redrawn.</summary>
public sealed record InboxDrawerItem(string Id, string Heading, string Text, string Outcome)
{
    public bool HasOutcome => Outcome.Length > 0;

    public static InboxDrawerItem From(InboxItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        string kind = item.Kind == InboxItemKind.Question ? "Question" : "Step";
        string outcome = (item.State, item.ClosedBy) switch
        {
            (InboxItemState.Open, _) => string.Empty,
            (InboxItemState.Answered, _) => $"Answered: {item.Answer}",
            (InboxItemState.Done, _) => item.Answer is { } note ? $"Done. Note: {note}" : "Done.",
            (InboxItemState.Dropped, InboxClosedBy.Session) => "Withdrawn by the session.",
            _ => "Dropped without an answer.",
        };
        string asked = item.AskedCount > 1 ? $", asked {item.AskedCount} times" : string.Empty;

        return new InboxDrawerItem(item.Id, $"{kind} {item.Id} ({CardInbox.Describe(item.State)}{asked})", item.Text, outcome);
    }
}

/// <summary>The drawer's Inbox section: the card on show's open items and its last few closed ones with their answers.</summary>
public sealed class InboxDrawerSectionViewModel : ObservableObject
{
    public const int ClosedShown = 5;

    private readonly IInbox _inbox;
    private volatile string? _cardKey;
    private string _failure = string.Empty;

    public InboxDrawerSectionViewModel(IInbox inbox) => _inbox = inbox;

    /// <summary>The card on show, or null. Written on the UI thread, read by the refresh participant.</summary>
    public string? CardKey => _cardKey;

    public ObservableCollection<object> Open { get; } = [];

    public ObservableCollection<object> Closed { get; } = [];

    public bool HasOpen => Open.Count > 0;

    public bool HasClosed => Closed.Count > 0;

    public bool IsEmpty => Open.Count == 0 && Closed.Count == 0;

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

    /// <summary>Follows the drawer to another card and loads its items. Call on the UI thread.</summary>
    public async Task ShowCardAsync(string? cardKey, CancellationToken cancellationToken)
    {
        _cardKey = string.IsNullOrEmpty(cardKey) ? null : cardKey;

        if (_cardKey is not { } key)
        {
            Show(null, []);

            return;
        }

        try
        {
            IReadOnlyList<InboxItem> items = await _inbox.ListForCardAsync(key, cancellationToken);
            Show(key, items);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            TheseusLog.Error(exception, "Could not read the inbox of {Card}", key);
            Failure = $"Could not read this card's inbox: {exception.Message}";
        }
    }

    /// <summary>Shows a card's items, unless the drawer has moved to another card since they were read.</summary>
    public void Show(string? cardKey, IReadOnlyList<InboxItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (!string.Equals(cardKey, _cardKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Failure = string.Empty;
        InPlace.Update(Open, [.. items.Where(item => item.IsOpen).Select(InboxDrawerItem.From)]);
        InPlace.Update(Closed, [.. items
            .Where(item => !item.IsOpen)
            .OrderByDescending(item => item.ClosedUtc)
            .Take(ClosedShown)
            .Select(InboxDrawerItem.From)]);
        Raise(nameof(HasOpen));
        Raise(nameof(HasClosed));
        Raise(nameof(IsEmpty));
    }
}
