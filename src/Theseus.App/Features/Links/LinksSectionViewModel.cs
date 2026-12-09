using System.Collections.ObjectModel;
using System.Globalization;
using Theseus.App.ViewModels;
using Theseus.Core.Diagnostics;
using Theseus.Core.Events;
using Theseus.Core.Links;
using Theseus.Core.Notes;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Links;

/// <summary>One link as the drawer shows it, wholly in words. A record, so an unchanged row is not redrawn.</summary>
/// <param name="Detail">The blocking pull requests and their state, the reason, and who made the link when.</param>
/// <param name="Outcome">For a closed link, what closed it; otherwise empty.</param>
/// <param name="IsOpen">Whether the owner's clear and withdraw apply.</param>
public sealed record LinkRow(string Id, string Heading, string Detail, string Outcome, bool IsOpen, bool Abandoned)
{
    public bool HasOutcome => Outcome.Length > 0;

    public static LinkRow Blocker(LinkView view, TimeZoneInfo zone) =>
        From(view, $"Blocked by {Phrase(view)}", zone);

    public static LinkRow Blocked(LinkView view, TimeZoneInfo zone) =>
        From(view, $"Blocks {LinkTexts.Card(view.Link.CardTitle, view.Link.Card)}"
                   + (view.Link.Blocker.IsCard ? string.Empty : $" through {Phrase(view)}"), zone);

    private static LinkRow From(LinkView view, string heading, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(zone);

        BlockLink link = view.Link;
        List<string> lines = [];

        foreach (PullRequestRecord record in view.Reading.Records)
        {
            lines.Add($"{LinkTexts.Named(record.State)}: {PullRequestView.Word(record.State.Status)}");
        }

        foreach (string url in view.Reading.Unseen)
        {
            lines.Add($"{url}: not seen yet");
        }

        if (link.Blocker.IsCard && view.Reading.Records.Count == 0 && view.Reading.Unseen.Count == 0)
        {
            lines.Add("The blocking card watches no pull requests, so this link clears only by hand.");
        }

        if (view.BlockerAbandoned)
        {
            lines.Add("Blocker abandoned: the block stays in place.");
        }

        if (link.Reason is { Length: > 0 } reason)
        {
            lines.Add($"Reason: {reason}");
        }

        lines.Add($"Made by {(link.MadeBySession is { } session ? $"session {session}" : "the owner")} on {At(link.MadeUtc, zone)}; link {link.Id}.");

        string outcome = link.IsOpen
            ? string.Empty
            : $"{(link.State == LinkState.Cleared ? "Cleared" : "Withdrawn")} on {At(link.ClosedUtc ?? link.MadeUtc, zone)}: {link.Closure?.Text}.";

        return new LinkRow(link.Id, heading, string.Join('\n', lines), outcome, link.IsOpen, view.BlockerAbandoned);
    }

    private static string Phrase(LinkView view) =>
        LinkTexts.Blocker(view.Link.Blocker, view.Link.Blocker.IsCard ? null : view.Reading.Records.FirstOrDefault());

    private static string At(DateTimeOffset time, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(time, zone).ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
}

public sealed record LinkCardChoice(string Key, string Title)
{
    public string Label => $"{Title} ({Key})";
}

/// <summary>
/// The drawer's Links section for the card on show: what blocks it, what it blocks, what cleared
/// lately, and the owner's add, clear and withdraw.
/// </summary>
public sealed class LinksSectionViewModel : ObservableObject
{
    public const string NoAutomaticClearing =
        "Automatic clearing needs a pack with an event source; without one, links here clear only by hand.";

    private readonly LinkBook _book;
    private readonly ICardDirectory _directory;
    private readonly IRefreshRequests _refresh;
    private volatile string? _cardKey;
    private IReadOnlyList<LinkCardChoice> _cards = [];
    private LinkCardChoice? _selectedCard;
    private string _pullRequest = string.Empty;
    private string _reason = string.Empty;
    private string _failure = string.Empty;
    private bool _busy;

    public LinksSectionViewModel(LinkBook book, ICardDirectory directory, IRefreshRequests refresh, bool automaticClearing)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(refresh);

        _book = book;
        _directory = directory;
        _refresh = refresh;
        Note = automaticClearing ? string.Empty : NoAutomaticClearing;
        AddCommand = new LinkCommand(_ => AddAsync(), _ => !_busy && _cardKey is not null);
        ClearCommand = new LinkCommand(id => ActAsync(id, "clear", _book.ClearAsync), id => !_busy && id is string);
        WithdrawCommand = new LinkCommand(id => ActAsync(id, "withdraw", _book.WithdrawAsync), id => !_busy && id is string);
    }

    /// <summary>The card on show, or null. Written on the UI thread, read by the refresh participant.</summary>
    public string? CardKey => _cardKey;

    public ObservableCollection<object> Blockers { get; } = [];

    public ObservableCollection<object> Blocks { get; } = [];

    public ObservableCollection<object> Closed { get; } = [];

    public bool HasBlockers => Blockers.Count > 0;

    public bool HasBlocks => Blocks.Count > 0;

    public bool HasClosed => Closed.Count > 0;

    public bool IsEmpty => Blockers.Count == 0 && Blocks.Count == 0 && Closed.Count == 0;

    public string Note { get; }

    public bool HasNote => Note.Length > 0;

    public IReadOnlyList<LinkCardChoice> Cards
    {
        get => _cards;
        private set => Set(ref _cards, value);
    }

    public LinkCardChoice? SelectedCard
    {
        get => _selectedCard;
        set => Set(ref _selectedCard, value);
    }

    public string PullRequestText
    {
        get => _pullRequest;
        set => Set(ref _pullRequest, value ?? string.Empty);
    }

    public string ReasonText
    {
        get => _reason;
        set => Set(ref _reason, value ?? string.Empty);
    }

    public bool IsBusy
    {
        get => _busy;
        private set
        {
            if (Set(ref _busy, value))
            {
                Raise(nameof(CanEdit));
                AddCommand.RaiseCanExecuteChanged();
                ClearCommand.RaiseCanExecuteChanged();
                WithdrawCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool CanEdit => !_busy;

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

    public LinkCommand AddCommand { get; }

    public LinkCommand ClearCommand { get; }

    public LinkCommand WithdrawCommand { get; }

    /// <summary>Follows the drawer to another card. Call on the UI thread; the next refresh fills the section.</summary>
    public void Follow(string? cardKey)
    {
        string? key = string.IsNullOrEmpty(cardKey) ? null : cardKey;

        if (string.Equals(key, _cardKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _cardKey = key;
        Failure = string.Empty;
        PullRequestText = string.Empty;
        ReasonText = string.Empty;
        SelectedCard = null;
        Show(key, [], [], [], Cards);
        AddCommand.RaiseCanExecuteChanged();
        _refresh.Request("the drawer shows another card's links");
    }

    /// <summary>Shows a card's links, unless the drawer has moved to another card since they were read. Call on the UI thread.</summary>
    /// <param name="cards">The cards the owner can pick as a blocker.</param>
    public void Show(
        string? cardKey,
        IReadOnlyList<LinkRow> blockers,
        IReadOnlyList<LinkRow> blocks,
        IReadOnlyList<LinkRow> closed,
        IReadOnlyList<LinkCardChoice> cards)
    {
        ArgumentNullException.ThrowIfNull(blockers);
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(closed);
        ArgumentNullException.ThrowIfNull(cards);

        if (!string.Equals(cardKey, _cardKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        InPlace.Update(Blockers, [.. blockers]);
        InPlace.Update(Blocks, [.. blocks]);
        InPlace.Update(Closed, [.. closed]);

        List<LinkCardChoice> choices = [.. cards.Where(card => !string.Equals(card.Key, cardKey, StringComparison.OrdinalIgnoreCase))];

        if (!choices.SequenceEqual(Cards))
        {
            LinkCardChoice? selected = SelectedCard;

            Cards = choices;
            SelectedCard = selected is null ? null : choices.FirstOrDefault(choice => choice == selected);
        }

        Raise(nameof(HasBlockers));
        Raise(nameof(HasBlocks));
        Raise(nameof(HasClosed));
        Raise(nameof(IsEmpty));
    }

    private async Task AddAsync()
    {
        if (_cardKey is not { } card)
        {
            return;
        }

        string pullRequest = PullRequestText.Trim();
        string? named = pullRequest.Length > 0 ? pullRequest : SelectedCard?.Key;

        if (named is null)
        {
            Failure = "Pick a card or paste a pull request address.";

            return;
        }

        string reason = ReasonText;
        bool added = await RunAsync("add a blocker", async cancellationToken =>
        {
            (LinkBlocker? blocker, string? refusal) = await LinkTools.ParseAsync(named, _directory, cancellationToken);

            if (blocker is null)
            {
                return refusal;
            }

            IReadOnlyList<NoteCard> cards = await _directory.CardsAsync(cancellationToken);
            string title = cards.FirstOrDefault(known => string.Equals(known.Key, card, StringComparison.OrdinalIgnoreCase))?.Title ?? card;

            return (await _book.LinkAsync(new LinkRequest(card, title, blocker, reason, MadeBySession: null), cancellationToken)).Refusal;
        });

        if (added)
        {
            PullRequestText = string.Empty;
            ReasonText = string.Empty;
            SelectedCard = null;
        }
    }

    private Task ActAsync(object? id, string what, Func<string, LinkActor, CancellationToken, Task<LinkOutcome>> act) =>
        id is not string linkId
            ? Task.CompletedTask
            : RunAsync($"{what} link {linkId}", async cancellationToken =>
                (await act(linkId, LinkActor.Owner, cancellationToken)).Refusal);
    /// <returns>True when the work was done; false when it was refused or failed, which <see cref="Failure"/> then says.</returns>
    private async Task<bool> RunAsync(string what, Func<CancellationToken, Task<string?>> work)
    {
        IsBusy = true;
        Failure = string.Empty;

        try
        {
            string? refusal = await Task.Run(() => work(CancellationToken.None));

            _refresh.Request($"the owner chose to {what}");

            if (refusal is not null)
            {
                Failure = refusal;

                return false;
            }

            return true;
        }
        catch (Exception exception)
        {
            TheseusLog.Error(exception, "Could not {What}", what);
            Failure = $"Could not {what}: {exception.Message}";

            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
