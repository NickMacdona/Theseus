using System.Collections.ObjectModel;
using System.Windows.Input;
using Theseus.App.Features.Delivery;
using Theseus.App.ViewModels;
using Theseus.Core.Notes;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Notes;

/// <summary>One note in a card's thread, as the drawer shows it.</summary>
internal sealed record NoteRow(string MessageId, string Who, string When, string State, string Text)
{
    public static NoteRow From(NoteEntry note, IReadOnlyList<NoteCard> cards)
    {
        ArgumentNullException.ThrowIfNull(note);

        string other = note.CounterpartKey is not { } key
            ? "the owner"
            : cards.FirstOrDefault(card => string.Equals(card.Key, key, StringComparison.OrdinalIgnoreCase)) is { } card
                ? $"\"{card.Title}\" ({card.Key})"
                : key;

        return new NoteRow(note.MessageId, note.Sent ? $"To {other}" : $"From {other}", DeliveryRow.Time(note.AtUtc),
            note.Delivery.Describe(), note.Text);
    }
}

/// <summary>Reads a card's note thread; off the UI thread throughout.</summary>
internal sealed class NoteThread(ICardDirectory directory, NoteHistory history)
{
    /// <summary>How many notes the drawer lists.</summary>
    public const int Limit = 30;

    public async Task<IReadOnlyList<NoteRow>> ReadAsync(string cardKey, CancellationToken cancellationToken)
    {
        IReadOnlyList<NoteCard> cards = await directory.CardsAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<NoteEntry> notes = await history.ReadAsync(cardKey, null, Limit, cancellationToken).ConfigureAwait(false);

        return [.. notes.Select(note => NoteRow.From(note, cards))];
    }
}

/// <summary>The drawer's "Notes" section: the card's thread, and a box for the owner to send it a note.</summary>
internal sealed class NotesSectionViewModel : ObservableObject
{
    private readonly NoteThread _thread;
    private readonly Func<string, string, CancellationToken, Task> _send;
    private readonly IRefreshRequests _refresh;
    private IReadOnlyList<NoteRow> _shown = [];
    private volatile string? _key;
    private string _draft = string.Empty;
    private string _failure = string.Empty;
    private bool _isSending;

    /// <param name="send">Sends the owner's note to a card.</param>
    public NotesSectionViewModel(NoteThread thread, Func<string, string, CancellationToken, Task> send, IRefreshRequests refresh)
    {
        _thread = thread;
        _send = send;
        _refresh = refresh;

        SendCommand = new RelayCommand(async _ => await SendAsync(), _ => CanSend);
    }

    /// <summary>The card on show, read by the refresh off the UI thread.</summary>
    public string? ShownKey => _key;

    public ObservableCollection<NoteRow> Notes { get; } = [];

    public RelayCommand SendCommand { get; }

    public string Summary => Notes.Count == 0
        ? "No notes yet."
        : $"The {Notes.Count} most recent note(s), newest first; at most {NoteThread.Limit} are listed.";

    /// <summary>The note being typed.</summary>
    public string Draft
    {
        get => _draft;
        set
        {
            if (Set(ref _draft, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>Why the last send or read failed, or empty.</summary>
    public string Failure
    {
        get => _failure;
        private set => Set(ref _failure, value);
    }

    public bool IsSending
    {
        get => _isSending;
        private set
        {
            if (Set(ref _isSending, value))
            {
                Raise(nameof(CanSend));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool CanSend => !_isSending && _key is not null && !string.IsNullOrWhiteSpace(_draft);

    /// <summary>Switches to another card and reads its thread at once, off the UI thread.</summary>
    public async Task ShowAsync(string key)
    {
        _key = string.IsNullOrEmpty(key) ? null : key;
        Failure = string.Empty;
        Draft = string.Empty;
        Apply(key, []);
        Raise(nameof(CanSend));

        if (_key is not null)
        {
            await ReloadAsync(key);
        }
    }

    /// <summary>Shows what a read found, if that card is still the one on show. Call on the UI thread.</summary>
    public void Apply(string key, IReadOnlyList<NoteRow> rows)
    {
        if (!string.Equals(string.IsNullOrEmpty(key) ? null : key, _key, StringComparison.OrdinalIgnoreCase)
            || rows.SequenceEqual(_shown))
        {
            return;
        }

        _shown = rows;
        Notes.Clear();

        foreach (NoteRow row in rows)
        {
            Notes.Add(row);
        }

        Raise(nameof(Summary));
    }

    public async Task ReloadAsync(string key)
    {
        try
        {
            Apply(key, await _thread.ReadAsync(key, CancellationToken.None));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failure = $"The notes for {key} could not be read: {exception.Message}";
        }
    }

    public async Task SendAsync()
    {
        if (_key is not { } key || !CanSend)
        {
            return;
        }

        IsSending = true;
        Failure = string.Empty;

        try
        {
            string text = _draft;
            await Task.Run(() => _send(key, text, CancellationToken.None));
            Draft = string.Empty;
            _refresh.Request($"the owner sent a note to {key}");
            await ReloadAsync(key);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failure = $"The note was not sent: {exception.Message}";
        }
        finally
        {
            IsSending = false;
        }
    }
}
