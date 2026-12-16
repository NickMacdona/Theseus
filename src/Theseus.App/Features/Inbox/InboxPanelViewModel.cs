using System.Collections.ObjectModel;
using Theseus.App.ViewModels;
using Theseus.Core.Diagnostics;
using Theseus.Core.Inbox;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Inbox;

/// <summary>Every open item across all cards, oldest first, and what the owner can do to the one selected.</summary>
public sealed class InboxPanelViewModel : ObservableObject
{
    private readonly IInboxOwner _owner;
    private readonly IRefreshRequests _refresh;
    private readonly Action<string>? _openCard;
    private InboxRowViewModel? _selected;
    private string _answerText = string.Empty;
    private string _note = string.Empty;
    private string _failure = string.Empty;
    private bool _isBusy;

    /// <param name="openCard">Shows a card's drawer, by key. Null leaves card titles as plain text.</param>
    public InboxPanelViewModel(IInboxOwner owner, IRefreshRequests refresh, Action<string>? openCard)
    {
        _owner = owner;
        _refresh = refresh;
        _openCard = openCard;

        AnswerOptionCommand = new InboxCommand(
            option => RunAsync("answer", row => _owner.AnswerAsync(row.CardKey, row.Id, (string)option!, CancellationToken.None)),
            option => CanAct && IsQuestionSelected && option is string label && Selected!.Options.Contains(label));
        AnswerCommand = new InboxCommand(
            _ => RunAsync("answer", row => _owner.AnswerAsync(row.CardKey, row.Id, AnswerText, CancellationToken.None)),
            _ => CanAct && IsQuestionSelected && !string.IsNullOrWhiteSpace(AnswerText));
        DoneCommand = new InboxCommand(
            _ => RunAsync("mark done", row => _owner.MarkDoneAsync(row.CardKey, row.Id, Note, CancellationToken.None)),
            _ => CanAct && IsStepSelected);
        DropCommand = new InboxCommand(
            _ => RunAsync("drop", row => _owner.DropAsync(row.CardKey, row.Id, CancellationToken.None)),
            _ => CanAct);
        OpenCardCommand = new InboxCommand(
            key =>
            {
                _openCard!((string)key!);

                return Task.CompletedTask;
            },
            key => _openCard is not null && key is string);
    }

    public ObservableCollection<InboxRowViewModel> Items { get; } = [];

    /// <summary>Other features' waiting things, each guest drawing its own rows above the inbox's items.</summary>
    public ObservableCollection<IInboxGuest> Guests { get; } = [];

    public InboxCommand AnswerOptionCommand { get; }

    public InboxCommand AnswerCommand { get; }

    public InboxCommand DoneCommand { get; }

    public InboxCommand DropCommand { get; }

    public InboxCommand OpenCardCommand { get; }

    public bool CanOpenCards => _openCard is not null;

    public int OpenCount => Items.Count + Guests.Sum(guest => guest.Rows.Count);

    public string Summary => OpenCount switch
    {
        0 => "Nothing is waiting on you.",
        1 => "1 item waiting on you",
        int count => $"{count} items waiting on you",
    };

    public InboxRowViewModel? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                AnswerText = string.Empty;
                Note = string.Empty;
                Failure = string.Empty;
                Raise(nameof(HasSelection));
                Raise(nameof(IsQuestionSelected));
                Raise(nameof(IsStepSelected));
                RaiseCommands();
            }
        }
    }

    public bool HasSelection => _selected is not null;

    public bool IsQuestionSelected => _selected is { IsQuestion: true };

    public bool IsStepSelected => _selected is { IsQuestion: false };

    public string AnswerText
    {
        get => _answerText;
        set
        {
            if (Set(ref _answerText, value))
            {
                AnswerCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>The owner's optional note on a step marked done.</summary>
    public string Note
    {
        get => _note;
        set => Set(ref _note, value);
    }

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

    private bool CanAct => !_isBusy && _selected is not null;

    /// <summary>Shows a guest's rows from now on and counts them. Call on the UI thread, at startup.</summary>
    public void AddGuest(IInboxGuest guest)
    {
        ArgumentNullException.ThrowIfNull(guest);

        Guests.Add(guest);
        guest.Rows.CollectionChanged += (_, _) =>
        {
            Raise(nameof(OpenCount));
            Raise(nameof(Summary));
        };
        Raise(nameof(OpenCount));
        Raise(nameof(Summary));
    }

    /// <summary>
    /// Brings the list into line with the open items, oldest first, changing rows in place so the
    /// selection and the text being typed survive a refresh. Call on the UI thread.
    /// </summary>
    public void Show(IReadOnlyList<InboxItem> open, Func<string, string> cardTitle, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(cardTitle);

        HashSet<string> wanted = [.. open.Select(RowKey)];

        for (int index = Items.Count - 1; index >= 0; index--)
        {
            if (!wanted.Contains(RowKey(Items[index])))
            {
                Remove(Items[index]);
            }
        }

        for (int index = 0; index < open.Count; index++)
        {
            InboxItem item = open[index];
            int current = IndexOf(RowKey(item));

            if (current < 0)
            {
                Items.Insert(index, new InboxRowViewModel(item));
                current = index;
            }
            else if (current != index)
            {
                Items.Move(current, index);
            }

            Items[index].Update(item, cardTitle(item.CardKey), nowUtc);
        }

        Raise(nameof(OpenCount));
        Raise(nameof(Summary));
    }

    private async Task RunAsync(string what, Func<InboxRowViewModel, Task<InboxOutcome>> action)
    {
        if (_selected is not { } row)
        {
            return;
        }

        IsBusy = true;
        Failure = string.Empty;

        try
        {
            InboxOutcome outcome = await action(row);

            if (outcome.Succeeded)
            {
                Remove(row);
                Raise(nameof(OpenCount));
                Raise(nameof(Summary));
            }
            else
            {
                Failure = outcome.Refusal!;
            }
        }
        catch (Exception exception)
        {
            // The window's edge: the failure is shown beside the button that caused it, not thrown into the dispatcher.
            TheseusLog.Error(exception, "Could not {Action} inbox item {Item} of {Card}", what, row.Id, row.CardKey);
            Failure = $"Could not {what} item {row.Id}: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
            _refresh.Request("an inbox item was acted on");
        }
    }

    private void Remove(InboxRowViewModel row)
    {
        int index = Items.IndexOf(row);

        if (index < 0)
        {
            return;
        }

        bool wasSelected = ReferenceEquals(row, _selected);
        Items.RemoveAt(index);

        if (wasSelected)
        {
            Selected = Items.Count == 0 ? null : Items[Math.Min(index, Items.Count - 1)];
        }
    }

    private int IndexOf(string key)
    {
        for (int index = 0; index < Items.Count; index++)
        {
            if (RowKey(Items[index]) == key)
            {
                return index;
            }
        }

        return -1;
    }

    private static string RowKey(InboxItem item) => $"{item.CardKey}\n{item.Id}";

    private static string RowKey(InboxRowViewModel row) => $"{row.CardKey}\n{row.Id}";

    private void RaiseCommands()
    {
        AnswerOptionCommand.RaiseCanExecuteChanged();
        AnswerCommand.RaiseCanExecuteChanged();
        DoneCommand.RaiseCanExecuteChanged();
        DropCommand.RaiseCanExecuteChanged();
    }
}

/// <summary>One open item in the panel. Kept by identity across refreshes; only what can change is updated.</summary>
public sealed class InboxRowViewModel : ObservableObject
{
    private string _cardTitle = string.Empty;
    private string _age = string.Empty;
    private string _askedAgain = string.Empty;

    public InboxRowViewModel(InboxItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        Id = item.Id;
        CardKey = item.CardKey;
        IsQuestion = item.Kind == InboxItemKind.Question;
        KindLabel = IsQuestion ? "Question" : "Step";
        Text = item.Text;
        FirstLine = InboxText.FirstLine(item.Text);
        Options = item.Options;
    }

    public string Id { get; }

    public string CardKey { get; }

    public bool IsQuestion { get; }

    public string KindLabel { get; }

    public string Text { get; }

    public string FirstLine { get; }

    public IReadOnlyList<string> Options { get; }

    public bool HasOptions => Options.Count > 0;

    public string CardTitle
    {
        get => _cardTitle;
        private set => Set(ref _cardTitle, value);
    }

    public string Age
    {
        get => _age;
        private set => Set(ref _age, value);
    }

    /// <summary>Empty unless the session asked more than once.</summary>
    public string AskedAgain
    {
        get => _askedAgain;
        private set
        {
            if (Set(ref _askedAgain, value))
            {
                Raise(nameof(WasAskedAgain));
            }
        }
    }

    public bool WasAskedAgain => _askedAgain.Length > 0;

    public void Update(InboxItem item, string cardTitle, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(item);

        CardTitle = cardTitle;
        Age = InboxAge.Format(nowUtc - item.CreatedUtc);
        AskedAgain = item.AskedCount > 1 ? $"asked {item.AskedCount} times" : string.Empty;
    }
}

public static class InboxAge
{
    public static string Format(TimeSpan age) => age switch
    {
        { TotalMinutes: < 1 } => "just now",
        { TotalHours: < 1 } => $"{(int)age.TotalMinutes}m",
        { TotalDays: < 1 } => $"{(int)age.TotalHours}h",
        _ => $"{(int)age.TotalDays}d",
    };
}
