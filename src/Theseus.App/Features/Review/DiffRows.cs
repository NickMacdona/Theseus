using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using Theseus.App.Features.Stream;
using Theseus.App.ViewModels;
using Theseus.Core.Events;
using Theseus.Core.Review;

namespace Theseus.App.Features.Review;

/// <summary>One changed file in the window's list. The first file of each group carries the group's heading.</summary>
public sealed class DiffFileRow : ObservableObject
{
    private int _threads;

    public DiffFileRow(DiffRepositoryChanges changes, DiffSet set, DiffFileEntry entry, string? groupHeading)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(entry);

        Changes = changes;
        Group = set;
        Entry = entry;
        GroupHeading = groupHeading ?? string.Empty;
    }

    public DiffRepositoryChanges Changes { get; }

    public DiffSet Group { get; }

    public DiffFileEntry Entry { get; }

    public string GroupHeading { get; }

    public bool HasGroupHeading => GroupHeading.Length > 0;

    public string Path => Entry.OldPath is { Length: > 0 } old ? $"{old} -> {Entry.Path}" : Entry.Path;

    public string Status => Entry.Status switch
    {
        DiffFileStatus.Added => Entry.IsUntracked ? "new" : "added",
        DiffFileStatus.Deleted => "deleted",
        DiffFileStatus.Renamed => "renamed",
        _ => "modified",
    };

    public string Counts => Entry.IsBinary
        ? "binary"
        : Entry.Added is null ? string.Empty : $"+{Entry.Added} -{Entry.Removed}";

    public int Threads
    {
        get => _threads;
        set
        {
            if (Set(ref _threads, value))
            {
                Raise(nameof(ThreadsText));
            }
        }
    }

    public string ThreadsText => _threads == 0 ? string.Empty : _threads == 1 ? "1 thread" : $"{_threads} threads";
}

public sealed record DiffHunkRow(string Header);

/// <summary>A line of words among the diff's rows: why a file is not expanded, that it was capped, or a heading.</summary>
public sealed record DiffNoteRow(string Text);

/// <summary>One diff line. A class, so two lines with the same text are two rows.</summary>
public sealed class DiffLineRow(DiffLine line)
{
    public DiffLine Line { get; } = line;

    public string Old => Line.OldLine?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    public string New => Line.NewLine?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    public string Mark => Line.Kind switch
    {
        DiffLineKind.Added => "+",
        DiffLineKind.Removed => "-",
        _ => " ",
    };

    public string Text => Line.NoNewlineAtEnd ? Line.Text + "   (no newline at the end of the file)" : Line.Text;

    public bool IsAdded => Line.Kind == DiffLineKind.Added;

    public bool IsRemoved => Line.Kind == DiffLineKind.Removed;
}

/// <summary>The box a new thread's first comment is typed into, shown under the picked lines.</summary>
public sealed class DiffCommentBoxRow : ObservableObject
{
    private string _text = string.Empty;

    public DiffCommentBoxRow(IReadOnlyList<DiffLineRow> lines, string where, Func<DiffCommentBoxRow, Task> save, Action cancel)
    {
        Lines = lines;
        Where = where;
        SaveCommand = new AsyncCommand(() => save(this), () => !string.IsNullOrWhiteSpace(_text));
        CancelCommand = new RelayCommand(_ => cancel());
    }

    public IReadOnlyList<DiffLineRow> Lines { get; }

    public string Where { get; }

    public string Text
    {
        get => _text;
        set => Set(ref _text, value);
    }

    public ICommand SaveCommand { get; }

    public ICommand CancelCommand { get; }
}

public sealed record DiffCommentItem(string Heading, string Text, string Note, bool IsOwner);

/// <summary>
/// One board thread in the window, shown under its lines and in the threads panel. One instance
/// per thread for as long as the window is open, updated in place, so a refresh keeps what is
/// half typed into <see cref="Draft"/>.
/// </summary>
public sealed class DiffThreadViewModel : ObservableObject
{
    private BoardThreadView _view;
    private string _heading = string.Empty;
    private string _state = string.Empty;
    private string _snapshot = string.Empty;
    private string _draft = string.Empty;
    private string _outcome = string.Empty;
    private string _mirrorWhy = string.Empty;
    private bool _canMirror;
    private BoardMirrorTarget? _mirror;
    private bool _updated;

    public DiffThreadViewModel(BoardThreadView view, IDiffThreadActions actions)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(actions);

        _view = view;
        OpenInSessionCommand = new AsyncCommand(() => actions.OpenInSessionAsync(this));
        AddCommentCommand = new AsyncCommand(() => actions.AddCommentAsync(this), () => !string.IsNullOrWhiteSpace(_draft));
        ResolveCommand = new AsyncCommand(() => actions.ResolveAsync(this), () => IsOpen);
        ReopenCommand = new AsyncCommand(() => actions.ReopenAsync(this), () => !IsOpen);
        MirrorCommand = new AsyncCommand(() => actions.MirrorAsync(this), () => _canMirror);
        ShowCommand = new RelayCommand(_ => actions.Reveal(this));
    }

    public BoardThreadView View => _view;

    public string Id => _view.Id;

    public ObservableCollection<object> Comments { get; } = [];

    public string Heading
    {
        get => _heading;
        private set => Set(ref _heading, value);
    }

    /// <summary>Open or resolved, where the owner's side stands with the session, whether the lines still stand, and where it was mirrored.</summary>
    public string State
    {
        get => _state;
        private set => Set(ref _state, value);
    }

    /// <summary>The diff lines as they stood when the thread was made.</summary>
    public string Snapshot
    {
        get => _snapshot;
        private set => Set(ref _snapshot, value);
    }

    public bool IsOpen => _view.Status == BoardThreadStatus.Open;

    public bool IsOutdated => _view.Position is { IsOutdated: true };

    public bool NeedsAttention => _view.Delivery == BoardDelivery.NotSent || _view.Unread > 0;

    public string SendLabel => _view.NotSent > 0 ? "Open in session" : "Send again";

    public string Draft
    {
        get => _draft;
        set => Set(ref _draft, value);
    }

    /// <summary>What the last action on this thread came to.</summary>
    public string Outcome
    {
        get => _outcome;
        set
        {
            if (Set(ref _outcome, value))
            {
                Raise(nameof(HasOutcome));
            }
        }
    }

    public bool HasOutcome => _outcome.Length > 0;

    public bool CanMirror
    {
        get => _canMirror;
        private set => Set(ref _canMirror, value);
    }

    /// <summary>Why the thread cannot be mirrored, when it cannot.</summary>
    public string MirrorWhy
    {
        get => _mirrorWhy;
        private set => Set(ref _mirrorWhy, value);
    }

    public ICommand OpenInSessionCommand { get; }

    public ICommand AddCommentCommand { get; }

    public ICommand ResolveCommand { get; }

    public ICommand ReopenCommand { get; }

    public ICommand MirrorCommand { get; }

    public ICommand ShowCommand { get; }

    public void Update(BoardThreadView view, BoardMirrorTarget? mirror, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(view);

        if (_updated && _view == view && _mirror == mirror)
        {
            return;
        }

        _updated = true;
        _mirror = mirror;
        _view = view;
        Heading = HeadingOf(view);
        State = StateOf(view);
        Snapshot = string.Join('\n', view.Snapshot.Select(line => $"{(line.Picked ? ">" : " ")}{Mark(line.Kind)}{line.Text}"));
        CanMirror = mirror is { CanMirror: true };
        MirrorWhy = mirror is { CanMirror: false } ? mirror.Why ?? string.Empty : string.Empty;
        InPlace.Update(Comments, [.. CommentItems(view, zone)]);

        Raise(nameof(IsOpen));
        Raise(nameof(IsOutdated));
        Raise(nameof(NeedsAttention));
        Raise(nameof(SendLabel));
        Raise(nameof(View));
        CommandManager.InvalidateRequerySuggested();
    }

    public static IReadOnlyList<DiffCommentItem> CommentItems(BoardThreadView view, TimeZoneInfo zone) =>
    [
        .. view.Comments.Select(comment => new DiffCommentItem(
            $"{(comment.Author == BoardAuthor.Owner ? "You" : "The session")}, {TimeZoneInfo.ConvertTime(comment.AtUtc, zone).ToString("d MMM HH:mm", CultureInfo.InvariantCulture)}",
            comment.Text,
            comment switch
            {
                { Author: BoardAuthor.Owner, Sent: false } => "not sent",
                { Unread: true } => "new",
                { Mirrored: true } => "mirrored",
                _ => string.Empty,
            },
            comment.Author == BoardAuthor.Owner)),
    ];

    public static string HeadingOf(BoardThreadView view)
    {
        string lines = view.StartLine == view.EndLine ? $"line {view.StartLine}" : $"lines {view.StartLine}-{view.EndLine}";
        string side = view.Side == BoardSide.Old ? "removed " : string.Empty;
        string at = view.Commit is { Length: > 0 } commit ? $"at {Commits.Short(commit)}" : "not committed";

        return $"{view.Id}: {view.File} {side}{lines} {at}";
    }

    public static string StateOf(BoardThreadView view)
    {
        List<string> words = [BoardReviewText.Status(view.Status), BoardThreadView.Word(view.Delivery)];

        if (view.Position is { Kind: not BoardPositionKind.Current } position)
        {
            words.Add(position.Words);
        }

        if (view.Mirror is { } mirror)
        {
            words.Add(view.HostThread is { } host ? $"mirrored to pull request {mirror.PullRequestId} ({host})" : $"mirrored to pull request {mirror.PullRequestId}");
        }

        return string.Join(", ", words);
    }

    private static char Mark(DiffLineKind kind) => kind switch
    {
        DiffLineKind.Added => '+',
        DiffLineKind.Removed => '-',
        _ => ' ',
    };
}

/// <summary>What a thread's buttons do; the window's view model does them.</summary>
public interface IDiffThreadActions
{
    Task OpenInSessionAsync(DiffThreadViewModel thread);

    Task AddCommentAsync(DiffThreadViewModel thread);

    Task ResolveAsync(DiffThreadViewModel thread);

    Task ReopenAsync(DiffThreadViewModel thread);

    Task MirrorAsync(DiffThreadViewModel thread);

    void Reveal(DiffThreadViewModel thread);
}
