using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using Theseus.App.Features.Stream;
using Theseus.App.ViewModels;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Review;
using Theseus.Core.Streams;

namespace Theseus.App.Features.Review;

/// <summary>What the window shows of a card's threads, read off the UI thread and applied on it.</summary>
public sealed record DiffThreadsState(BoardCardView View, IReadOnlyDictionary<string, BoardMirrorTarget> Mirror);

/// <summary>
/// The "Review changes" window of one card: its repositories' changed files, one file's diff, and
/// the card's board threads. Everything that reads git or files is awaited; nothing here blocks.
/// The buttons and the keyboard go through the public <c>...Async</c> methods, which are also what
/// the tests call.
/// </summary>
public sealed class DiffReviewViewModel : ObservableObject, IDiffThreadActions
{
    private static readonly DiffNoteRow UnplacedNote = new("Threads on lines this diff does not show now:");

    private readonly BoardReviewService _service;
    private readonly Workstream _card;
    private readonly Func<string, BoardQueue> _queue;
    private readonly Func<ReviewCardView?> _host;
    private readonly Func<DateTimeOffset> _now;
    private readonly TimeSpan _trunkStale;
    private readonly TimeZoneInfo _zone;
    private readonly List<object> _fileRows = [];
    private DiffTarget? _target;
    private DiffFileRow? _selectedFile;
    private DiffFile? _file;
    private DiffCommentBoxRow? _box;
    private IReadOnlyList<DiffLineRow> _selection = [];
    private string _status = string.Empty;
    private string _fileHeading = "No file selected.";
    private bool _busy;
    private int _showing;
    private DiffThreadViewModel? _lastRevealed;

    /// <param name="queue">Where the messages sent to a card stand in its mailbox.</param>
    /// <param name="host">What the card's watched pull requests report, for linking a mirrored thread to the host's own; null when none.</param>
    /// <param name="trunkStale">The trunk's last fetched commit is dated in the facts when it is older than this.</param>
    public DiffReviewViewModel(
        BoardReviewService service,
        Workstream card,
        Func<string, BoardQueue> queue,
        Func<ReviewCardView?> host,
        Func<DateTimeOffset> now,
        TimeSpan trunkStale,
        TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(zone);

        _service = service;
        _card = card;
        _queue = queue;
        _host = host;
        _now = now;
        _trunkStale = trunkStale;
        _zone = zone;

        CommentCommand = new RelayCommand(_ => StartComment(_selection), _ => CanComment);
        SendAllCommand = new AsyncCommand(() => SendAllAsync(CancellationToken.None));
        ReloadCommand = new AsyncCommand(() => LoadAsync(CancellationToken.None), () => !_busy);
        NextFileCommand = new RelayCommand(_ => StepFile(1));
        PreviousFileCommand = new RelayCommand(_ => StepFile(-1));
        NextThreadCommand = new RelayCommand(_ => StepThread(1));
        PreviousThreadCommand = new RelayCommand(_ => StepThread(-1));
    }

    /// <summary>Asks the view to bring a row into sight.</summary>
    public event Action<object>? RevealRequested;

    public string CardKey => _card.Key;

    public string Title => $"Review changes - {_card.Title}";

    /// <summary>One line per repository: what it is compared with, or why it cannot be.</summary>
    public ObservableCollection<string> Facts { get; } = [];

    public ObservableCollection<DiffFileRow> Files { get; } = [];

    /// <summary>The selected file's hunks and lines, with its threads and the comment box among them.</summary>
    public ObservableCollection<object> Rows { get; } = [];

    /// <summary>Every thread of the card, whichever file it is on.</summary>
    public ObservableCollection<DiffThreadViewModel> Threads { get; } = [];

    public ICommand CommentCommand { get; }

    public ICommand SendAllCommand { get; }

    public ICommand ReloadCommand { get; }

    public ICommand NextFileCommand { get; }

    public ICommand PreviousFileCommand { get; }

    public ICommand NextThreadCommand { get; }

    public ICommand PreviousThreadCommand { get; }

    public DiffFileRow? SelectedFile
    {
        get => _selectedFile;
        set
        {
            if (Set(ref _selectedFile, value))
            {
                _ = ShowFileAsync(value, CancellationToken.None);
            }
        }
    }

    public string FileHeading
    {
        get => _fileHeading;
        private set => Set(ref _fileHeading, value);
    }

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

    public bool IsBusy
    {
        get => _busy;
        private set => Set(ref _busy, value);
    }

    /// <summary>The diff lines picked in the view. Set by the view as its selection changes.</summary>
    public IReadOnlyList<DiffLineRow> Selection
    {
        get => _selection;
        set
        {
            _selection = value ?? [];
            Raise(nameof(CanComment));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool CanComment => _selection.Count > 0 && _file is not null;

    public int NotSent => Threads.Sum(thread => thread.View.Status == BoardThreadStatus.Open ? thread.View.NotSent : 0);

    public string SendAllLabel => NotSent == 0 ? "Send all" : $"Send all ({NotSent} not sent)";

    /// <summary>Reads what the card can diff and each repository's changed files, then the card's threads.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        Status = "Reading the changes...";

        try
        {
            (DiffTarget target, List<DiffRepositoryChanges> repositories) = await Task.Run(async () =>
            {
                DiffTarget read = await _service.Diffs.TargetAsync(_card, cancellationToken).ConfigureAwait(false);
                List<DiffRepositoryChanges> changes = [];

                foreach (DiffRepositoryTarget repository in read.Repositories)
                {
                    changes.Add(await _service.Diffs.ChangesAsync(repository, cancellationToken).ConfigureAwait(false));
                }

                return (read, changes);
            }, cancellationToken);

            _target = target;

            (string Repository, DiffSet Group, string Path)? kept = _selectedFile is { } before
                ? (before.Changes.Name, before.Group, before.Entry.Path)
                : null;

            Facts.Clear();
            Files.Clear();

            if (!target.CanDiff)
            {
                Facts.Add(target.Nothing ?? "This card has nothing to diff.");
            }
            else if (!target.HasStream)
            {
                Facts.Add("This card has no stream: showing the repository its working directory is in.");
            }

            foreach (DiffRepositoryChanges changes in repositories)
            {
                Facts.Add(FactOf(changes, target.Branch));

                foreach ((DiffSet group, IReadOnlyList<DiffFileEntry> entries, string heading) in new[]
                         {
                             (DiffSet.Committed, changes.Committed, $"{changes.Name}: committed on the branch"),
                             (DiffSet.Uncommitted, changes.Uncommitted, $"{changes.Name}: not committed yet"),
                         })
                {
                    for (int index = 0; index < entries.Count; index++)
                    {
                        Files.Add(new DiffFileRow(changes, group, entries[index], index == 0 ? $"{heading} ({entries.Count})" : null));
                    }
                }
            }

            Status = Files.Count == 0 && target.CanDiff ? "No changes: the branch is where the trunk is and the worktree is clean." : string.Empty;

            await RefreshThreadsAsync(cancellationToken);

            DiffFileRow? again = kept is { } wanted
                ? Files.FirstOrDefault(file => file.Changes.Name == wanted.Repository && file.Group == wanted.Group && file.Entry.Path == wanted.Path)
                : null;

            _selectedFile = again ?? Files.FirstOrDefault();
            Raise(nameof(SelectedFile));
            await ShowFileAsync(_selectedFile, cancellationToken);
        }
        catch (Exception exception) when (exception is CardDataException or GitCommandException or GitTimeoutException or GitNotFoundException)
        {
            TheseusLog.Error(exception, "Could not read the changes of {Card}", _card.Key);
            Status = $"Could not read the changes: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Reads one file's diff and shows it. The latest file asked for wins.</summary>
    public async Task ShowFileAsync(DiffFileRow? row, CancellationToken cancellationToken)
    {
        int showing = ++_showing;

        _box = null;
        Selection = [];

        if (row is null)
        {
            _file = null;
            _fileRows.Clear();
            Rows.Clear();
            FileHeading = "No file selected.";

            return;
        }

        try
        {
            DiffFile file = await Task.Run(() => _service.Diffs.FileAsync(row.Changes, row.Group, row.Entry, cancellationToken), cancellationToken);

            if (showing != _showing)
            {
                return;
            }

            _file = file;
            _fileRows.Clear();

            if (file.NotExpanded is { } why)
            {
                _fileRows.Add(new DiffNoteRow(why));
            }

            foreach (DiffHunk hunk in file.Body.Hunks)
            {
                _fileRows.Add(new DiffHunkRow(hunk.Header));

                foreach (DiffLine line in hunk.Lines)
                {
                    _fileRows.Add(new DiffLineRow(line));
                }
            }

            if (file.Body.IsCapped)
            {
                _fileRows.Add(new DiffNoteRow(
                    $"Showing the first {file.Body.KeptLines} of {file.Body.TotalLines} diff lines: the rest is past the limit set as diffMaxRenderedLines."));
            }
            else if (file.NotExpanded is null && file.Body.Hunks.Count == 0)
            {
                _fileRows.Add(new DiffNoteRow(row.Entry.Status == DiffFileStatus.Renamed ? "Renamed with no change to its content." : "No lines differ."));
            }

            FileHeading = $"{row.Changes.Name}: {row.Path} ({row.Status}{(row.Group == DiffSet.Uncommitted ? ", not committed yet" : string.Empty)})";
            Rows.Clear();

            foreach (object item in _fileRows)
            {
                Rows.Add(item);
            }

            PlaceExtras();
            MarkShownRead();
        }
        catch (Exception exception) when (exception is GitCommandException or GitTimeoutException or GitNotFoundException or IOException or InvalidOperationException)
        {
            TheseusLog.Error(exception, "Could not read the diff of {File} for {Card}", row.Entry.Path, _card.Key);
            Status = $"Could not read the diff of {row.Entry.Path}: {exception.Message}";
        }
    }

    /// <summary>Opens the comment box under the picked lines. Nothing is kept until it is saved.</summary>
    public void StartComment(IReadOnlyList<DiffLineRow> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        if (lines.Count == 0 || _file is null)
        {
            return;
        }

        List<DiffLineRow> ordered = [.. lines.OrderBy(line => _fileRows.IndexOf(line))];
        string where = ordered.Count == 1 ? "1 line picked" : $"{ordered.Count} lines picked";

        _box = new DiffCommentBoxRow(ordered, where, box => SaveCommentAsync(box, CancellationToken.None), CancelComment);
        PlaceExtras();
        RevealRequested?.Invoke(_box);
    }

    public void CancelComment()
    {
        _box = null;
        PlaceExtras();
    }

    /// <summary>Makes the thread from the comment box. It is kept, not sent.</summary>
    public async Task<BoardThread?> SaveCommentAsync(DiffCommentBoxRow box, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(box);

        if (_file is not { } file || _selectedFile is not { } row)
        {
            return null;
        }

        try
        {
            BoardThread thread = await _service.CreateThreadAsync(
                _card.Key, row.Changes.Worktree, _target?.Branch, file, [.. box.Lines.Select(line => line.Line)], box.Text, cancellationToken);

            _box = null;
            Status = $"Thread {thread.Id} is kept, not sent.";
            await RefreshThreadsAsync(cancellationToken);

            return thread;
        }
        catch (BoardReviewRefusal refusal)
        {
            Status = refusal.Message;

            return null;
        }
    }

    public Task OpenInSessionAsync(DiffThreadViewModel thread) =>
        ActAsync(thread, async () =>
        {
            SessionMessage message = await _service.OpenInSessionAsync(_card.Key, thread.Id, CancellationToken.None);

            return $"Sent to the card's session as message {message.Id}.";
        });

    public Task AddCommentAsync(DiffThreadViewModel thread) =>
        ActAsync(thread, async () =>
        {
            await _service.AddOwnerCommentAsync(_card.Key, thread.Id, thread.Draft, CancellationToken.None);
            thread.Draft = string.Empty;

            return "Comment kept, not sent.";
        });

    public Task ResolveAsync(DiffThreadViewModel thread) =>
        ActAsync(thread, async () =>
        {
            await _service.ResolveAsync(_card.Key, thread.Id, BoardAuthor.Owner, null, null, CancellationToken.None);

            return "Resolved.";
        });

    public Task ReopenAsync(DiffThreadViewModel thread) =>
        ActAsync(thread, async () =>
        {
            await _service.ReopenAsync(_card.Key, thread.Id, CancellationToken.None);

            return "Reopened.";
        });

    public Task MirrorAsync(DiffThreadViewModel thread) =>
        ActAsync(thread, async () => (await _service.MirrorAsync(_card.Key, thread.Id, CancellationToken.None)).Words);

    /// <summary>Sends every thread holding a comment not sent before, as one message.</summary>
    public async Task SendAllAsync(CancellationToken cancellationToken)
    {
        try
        {
            SessionMessage? message = await _service.SendAllAsync(_card.Key, cancellationToken);

            Status = message is null ? "Nothing to send: every comment was sent before." : $"Sent to the card's session as message {message.Id}.";
            await RefreshThreadsAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is BoardReviewRefusal or CardDataException or IOException)
        {
            Status = $"Could not send: {exception.Message}";
        }
    }

    /// <summary>Shows a thread's file and brings the thread into sight.</summary>
    public void Reveal(DiffThreadViewModel thread)
    {
        ArgumentNullException.ThrowIfNull(thread);

        _ = RevealAsync(thread, CancellationToken.None);
    }

    public async Task RevealAsync(DiffThreadViewModel thread, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(thread);

        DiffFileRow? row = Files.FirstOrDefault(file => IsOn(thread.View, file) && file.Group == thread.View.Set)
                           ?? Files.FirstOrDefault(file => IsOn(thread.View, file));

        if (row is null)
        {
            Status = $"{thread.View.File} is not among the changed files now.";

            return;
        }

        if (!ReferenceEquals(row, _selectedFile))
        {
            _selectedFile = row;
            Raise(nameof(SelectedFile));
            await ShowFileAsync(row, cancellationToken);
        }

        RevealRequested?.Invoke(thread);
    }

    /// <summary>The card's threads as they stand now. Reads files and git, so call it off the UI thread.</summary>
    public async Task<DiffThreadsState> ReadThreadsAsync(CancellationToken cancellationToken)
    {
        BoardCardView view = await _service.ViewAsync(_card.Key, _queue, withPositions: true, cancellationToken).ConfigureAwait(false);
        IReadOnlyDictionary<string, BoardMirrorTarget> mirror = await _service.MirrorTargetsAsync(_card.Key, cancellationToken).ConfigureAwait(false);

        if (_host() is { } host && view.Threads.Any(thread => thread.Mirror is not null))
        {
            IReadOnlyList<BoardThread> kept = await _service.ThreadsAsync(_card.Key, cancellationToken).ConfigureAwait(false);

            view = view with
            {
                Threads = [.. view.Threads.Select(thread => kept.FirstOrDefault(held => held.Id == thread.Id) is { } held
                    ? thread with { HostThread = BoardHostLink.Find(held, host) }
                    : thread)],
            };
        }

        return new DiffThreadsState(view, mirror);
    }

    /// <summary>Takes the card's threads, changing only what differs. Call on the thread that owns the view.</summary>
    public void Apply(DiffThreadsState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        for (int index = Threads.Count - 1; index >= 0; index--)
        {
            if (state.View.Threads.All(thread => thread.Id != Threads[index].Id))
            {
                Threads.RemoveAt(index);
            }
        }

        for (int index = 0; index < state.View.Threads.Count; index++)
        {
            BoardThreadView view = state.View.Threads[index];
            DiffThreadViewModel? known = Threads.FirstOrDefault(thread => thread.Id == view.Id);

            if (known is null)
            {
                known = new DiffThreadViewModel(view, this);
                Threads.Insert(Math.Min(index, Threads.Count), known);
            }
            else if (Threads.IndexOf(known) is int at && at != index && index < Threads.Count)
            {
                Threads.Move(at, index);
            }

            known.Update(view, state.Mirror.GetValueOrDefault(view.Id), _zone);
        }

        foreach (DiffFileRow file in Files)
        {
            file.Threads = Threads.Count(thread => IsOn(thread.View, file) && thread.View.Set == file.Group);
        }

        PlaceExtras();
        MarkShownRead();
        Raise(nameof(NotSent));
        Raise(nameof(SendAllLabel));
    }

    public async Task RefreshThreadsAsync(CancellationToken cancellationToken)
    {
        DiffThreadsState state = await Task.Run(() => ReadThreadsAsync(cancellationToken), cancellationToken);

        Apply(state);
    }

    private static bool IsOn(BoardThreadView thread, DiffFileRow file) =>
        string.Equals(thread.Repository, file.Changes.Name, StringComparison.OrdinalIgnoreCase)
        && string.Equals(thread.File, file.Entry.Path, StringComparison.Ordinal);

    private string FactOf(DiffRepositoryChanges changes, string? branch)
    {
        string on = branch is { Length: > 0 } ? $"{changes.Name}, branch {branch}" : changes.Name;

        if (changes.Trunk is not { } trunk)
        {
            return $"{on}: {changes.Problem}";
        }

        string compared = $"{on}: compared with {GitCommands.Remote}/{trunk.Name} as last fetched";
        TimeSpan age = _now() - trunk.CommitDate;

        if (age > _trunkStale)
        {
            compared += $"; its newest commit is dated {TimeZoneInfo.ConvertTime(trunk.CommitDate, _zone).ToString("d MMM yyyy", CultureInfo.InvariantCulture)}, {(int)age.TotalDays} days ago";
        }

        return changes.Problem is { } problem ? $"{compared}. {problem}" : compared + ".";
    }

    private async Task ActAsync(DiffThreadViewModel thread, Func<Task<string>> act)
    {
        try
        {
            thread.Outcome = await Task.Run(act);
        }
        catch (Exception exception) when (exception is BoardReviewRefusal or CardDataException or IOException or InvalidOperationException)
        {
            TheseusLog.Error(exception, "An action on board thread {Thread} of {Card} failed", thread.Id, _card.Key);
            thread.Outcome = exception.Message;
        }

        await RefreshThreadsAsync(CancellationToken.None);
    }

    private void StepFile(int by)
    {
        if (Files.Count == 0)
        {
            return;
        }

        int index = _selectedFile is null ? -1 : Files.IndexOf(_selectedFile);

        SelectedFile = Files[Math.Clamp(index + by, 0, Files.Count - 1)];
    }

    private void StepThread(int by)
    {
        if (Threads.Count == 0)
        {
            return;
        }

        int shown = -1;

        for (int index = 0; index < Threads.Count; index++)
        {
            if (ReferenceEquals(Threads[index], _lastRevealed))
            {
                shown = index;
            }
        }

        _lastRevealed = Threads[((shown + by) % Threads.Count + Threads.Count) % Threads.Count];
        Reveal(_lastRevealed);
    }

    // Records that the owner has had on show the session's comments on the threads of the file in view.
    private void MarkShownRead()
    {
        if (_selectedFile is not { } row)
        {
            return;
        }

        List<string> unread = [.. Threads.Where(thread => thread.View.Unread > 0 && IsOn(thread.View, row)).Select(thread => thread.Id)];

        if (unread.Count > 0)
        {
            _ = Task.Run(() => _service.MarkReadAsync(_card.Key, unread, CancellationToken.None));
        }
    }

    /// <summary>
    /// Puts the threads of the file in view and the comment box among the diff rows, moving only
    /// what is out of place, so the lines themselves are never touched and the scroll position holds.
    /// A thread sits under the last of its lines as the diff shows them now (its moved lines when
    /// it has moved); one whose lines the diff does not show, or that is outdated, goes after the last row.
    /// </summary>
    private void PlaceExtras()
    {
        List<(object? After, object Extra)> wanted = [];
        List<object> unplaced = [];

        if (_selectedFile is { } row)
        {
            foreach (DiffThreadViewModel thread in Threads.Where(thread => IsOn(thread.View, row)))
            {
                if (AnchorOf(thread.View) is { } anchor)
                {
                    wanted.Add((anchor, thread));
                }
                else
                {
                    unplaced.Add(thread);
                }
            }
        }

        if (_box is { } box)
        {
            wanted.Add((box.Lines[^1], box));
        }

        wanted = [.. wanted.OrderBy(pair => _fileRows.IndexOf(pair.After!))];

        if (unplaced.Count > 0)
        {
            object? last = _fileRows.Count > 0 ? _fileRows[^1] : null;

            wanted.Add((last, UnplacedNote));
            wanted.AddRange(unplaced.Select(thread => (last, thread)));
        }

        List<(object? After, object Extra)> shown = [];
        object? previous = null;

        foreach (object item in Rows)
        {
            if (IsExtra(item))
            {
                shown.Add((previous, item));
            }
            else
            {
                previous = item;
            }
        }

        if (shown.SequenceEqual(wanted))
        {
            return;
        }

        for (int index = Rows.Count - 1; index >= 0; index--)
        {
            if (IsExtra(Rows[index]))
            {
                Rows.RemoveAt(index);
            }
        }

        Dictionary<object, int> indexes = new(ReferenceEqualityComparer.Instance);

        for (int index = 0; index < Rows.Count; index++)
        {
            indexes[Rows[index]] = index;
        }

        for (int index = wanted.Count - 1; index >= 0; index--)
        {
            (object? after, object extra) = wanted[index];

            Rows.Insert(after is not null && indexes.TryGetValue(after, out int at) ? at + 1 : 0, extra);
        }
    }

    private static bool IsExtra(object item) => item is DiffThreadViewModel or DiffCommentBoxRow || ReferenceEquals(item, UnplacedNote);

    private DiffLineRow? AnchorOf(BoardThreadView thread)
    {
        if (thread.Position is { IsOutdated: true })
        {
            return null;
        }

        int line = thread.Position is { Kind: BoardPositionKind.Moved, EndLine: { } moved } ? moved : thread.EndLine;

        return _fileRows.OfType<DiffLineRow>().FirstOrDefault(row =>
            thread.Side == BoardSide.Old ? row.Line.Kind == DiffLineKind.Removed && row.Line.OldLine == line : row.Line.NewLine == line);
    }
}
