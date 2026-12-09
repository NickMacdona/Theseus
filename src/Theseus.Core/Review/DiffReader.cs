using System.Security.Cryptography;
using System.Text;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Streams;

namespace Theseus.Core.Review;

/// <summary>
/// The single surface for reading what a card changes: which repositories it has
/// (<see cref="TargetAsync"/>), each one's changed files against the merge base of its head with the
/// trunk as last fetched (<see cref="ChangesAsync"/>), and one file's diff on demand
/// (<see cref="FileAsync"/>). Nothing here fetches or writes. The committed listing and each
/// committed file's diff are kept per worktree while its merge base and head stay the same; what
/// the worktree holds uncommitted is read afresh every time. Safe from any thread.
/// </summary>
public sealed class DiffReader
{
    /// <summary>The most parsed files kept for one worktree.</summary>
    public const int MaxCachedFiles = 64;

    private const int BinaryProbeBytes = 8000;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly IGitRunner _git;
    private readonly ICardDataStore _data;
    private readonly IReadOnlyList<string> _trunkNames;
    private readonly DiffLimits _limits;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Kept> _kept = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _dates = new(StringComparer.Ordinal);

    /// <param name="trunkNames">The trunk is the first of these that exists as a remote-tracking branch.</param>
    public DiffReader(IGitRunner git, ICardDataStore data, IReadOnlyList<string> trunkNames, DiffLimits limits)
    {
        ArgumentNullException.ThrowIfNull(git);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(trunkNames);
        ArgumentNullException.ThrowIfNull(limits);

        _git = git;
        _data = data;
        _trunkNames = trunkNames;
        _limits = limits;
    }

    public DiffLimits Limits => _limits;

    /// <summary>How many times a committed listing or file was read from git rather than answered from what is kept.</summary>
    public int CommittedReads { get; private set; }

    /// <summary>
    /// The card's stream when it has one with repositories; otherwise its working directory when
    /// that is inside a git worktree; otherwise nothing, with the reason.
    /// </summary>
    public async Task<DiffTarget> TargetAsync(Workstream card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);

        CardStream? stream = await _data.ReadAsync<CardStream>(card.Key, CardStream.Section, cancellationToken).ConfigureAwait(false);

        if (stream is { Repos.Count: > 0 })
        {
            return new DiffTarget(card.Key, stream.Branch, true,
                [.. stream.Repos.Select(repo => new DiffRepositoryTarget(repo.Name, repo.Worktree))], null);
        }

        if (string.IsNullOrWhiteSpace(card.WorkingDirectory) || !Path.IsPathFullyQualified(card.WorkingDirectory)
            || !Directory.Exists(card.WorkingDirectory))
        {
            return new DiffTarget(card.Key, null, false, [], "This card has no stream, and its working directory is not a folder that exists.");
        }

        if (await _git.WorkTreeRootAsync(card.WorkingDirectory, cancellationToken).ConfigureAwait(false) is not { } root)
        {
            return new DiffTarget(card.Key, null, false, [], "This card has no stream, and its working directory is not inside a git repository.");
        }

        string? branch = await _git.CurrentBranchAsync(root, cancellationToken).ConfigureAwait(false);

        return new DiffTarget(card.Key, branch, false,
            [new DiffRepositoryTarget(Path.GetFileName(Path.TrimEndingDirectorySeparator(root)), root)], null);
    }

    /// <summary>The changed files of one repository. A repository that cannot be read comes back with its <see cref="DiffRepositoryChanges.Problem"/>.</summary>
    public async Task<DiffRepositoryChanges> ChangesAsync(DiffRepositoryTarget repository, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);

        if (!Directory.Exists(repository.Worktree))
        {
            return Unreadable(repository, null, $"The worktree {repository.Worktree} has not been made.");
        }

        try
        {
            if (await _git.HeadCommitAsync(repository.Worktree, cancellationToken).ConfigureAwait(false) is not { } head)
            {
                return Unreadable(repository, null, "The repository has no commit yet.");
            }

            IReadOnlyList<DiffFileEntry> uncommitted = await UncommittedAsync(repository.Worktree, cancellationToken).ConfigureAwait(false);

            if (await TrunkAsync(repository.Worktree, cancellationToken).ConfigureAwait(false) is not { } trunk)
            {
                return new DiffRepositoryChanges(repository.Name, repository.Worktree, head, null, null, [], uncommitted,
                    $"None of the trunk branches ({string.Join(", ", _trunkNames)}) exists as a remote-tracking branch here, so there is nothing to compare the branch with.");
            }

            if (await _git.MergeBaseAsync(repository.Worktree, head, trunk.Commit, cancellationToken).ConfigureAwait(false) is not { } mergeBase)
            {
                return new DiffRepositoryChanges(repository.Name, repository.Worktree, head, trunk, null, [], uncommitted,
                    $"The branch shares no history with {GitCommands.Remote}/{trunk.Name}.");
            }

            IReadOnlyList<DiffFileEntry> committed = await CommittedAsync(repository.Worktree, mergeBase, head, cancellationToken).ConfigureAwait(false);

            return new DiffRepositoryChanges(repository.Name, repository.Worktree, head, trunk, mergeBase, committed, uncommitted, null);
        }
        catch (Exception exception) when (exception is GitCommandException or GitTimeoutException or GitNotFoundException or FormatException)
        {
            return Unreadable(repository, null, exception.Message);
        }
    }

    /// <summary>One file's diff. A binary file or one over the size limit comes back not expanded, saying why.</summary>
    /// <exception cref="GitCommandException">Git refused.</exception>
    public async Task<DiffFile> FileAsync(DiffRepositoryChanges changes, DiffSet set, DiffFileEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(entry);

        if (changes.Head is not { } head)
        {
            throw new InvalidOperationException($"The repository {changes.Name} has no head to read a diff at.");
        }

        return set == DiffSet.Committed
            ? await CommittedFileAsync(changes, head, entry, cancellationToken).ConfigureAwait(false)
            : await UncommittedFileAsync(changes, head, entry, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The commit checked out in a worktree, or null when the folder is not there or has no commit.</summary>
    public async Task<string?> HeadAsync(string worktree, CancellationToken cancellationToken) =>
        Directory.Exists(worktree) ? await _git.HeadCommitAsync(worktree, cancellationToken).ConfigureAwait(false) : null;

    /// <summary>A file's lines as the commit holds them, or null when the commit has no such file.</summary>
    public async Task<IReadOnlyList<string>?> LinesAtAsync(string worktree, string commit, string file, CancellationToken cancellationToken) =>
        await _git.FileContentAsync(worktree, commit, file, cancellationToken).ConfigureAwait(false) is { } content
            ? DiffParser.Lines(content)
            : null;

    /// <summary>A file's lines and content hash as the worktree holds it now, or null when it is not there.</summary>
    public static async Task<(IReadOnlyList<string> Lines, string Hash)?> LinesOnDiskAsync(string worktree, string file, CancellationToken cancellationToken)
    {
        string path = Path.Combine(worktree, file);

        try
        {
            byte[] bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);

            return (DiffParser.Lines(Utf8.GetString(bytes)), Hash(bytes));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static DiffRepositoryChanges Unreadable(DiffRepositoryTarget repository, string? head, string problem) =>
        new(repository.Name, repository.Worktree, head, null, null, [], [], problem);

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private async Task<DiffTrunk?> TrunkAsync(string worktree, CancellationToken cancellationToken)
    {
        foreach (string name in _trunkNames)
        {
            if (await _git.RemoteBranchCommitAsync(worktree, name, cancellationToken).ConfigureAwait(false) is not { } commit)
            {
                continue;
            }

            DateTimeOffset date;
            bool known;

            lock (_gate)
            {
                known = _dates.TryGetValue(commit, out date);
            }

            if (!known)
            {
                date = await _git.CommitDateAsync(worktree, commit, cancellationToken).ConfigureAwait(false);

                lock (_gate)
                {
                    _dates[commit] = date;
                }
            }

            return new DiffTrunk(name, commit, date);
        }

        return null;
    }

    private async Task<IReadOnlyList<DiffFileEntry>> CommittedAsync(string worktree, string mergeBase, string head, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_kept.TryGetValue(worktree, out Kept? kept) && kept.Is(mergeBase, head))
            {
                return kept.Files;
            }
        }

        GitChangeList listing = await _git.ChangedFilesAsync(worktree, mergeBase, head, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<DiffFileEntry> files = DiffParser.ParseChanges(listing.NameStatus, listing.LineCounts);

        lock (_gate)
        {
            CommittedReads++;
            _kept[worktree] = new Kept(mergeBase, head, files);
        }

        return files;
    }

    private async Task<IReadOnlyList<DiffFileEntry>> UncommittedAsync(string worktree, CancellationToken cancellationToken)
    {
        GitChangeList listing = await _git.UncommittedFilesAsync(worktree, cancellationToken).ConfigureAwait(false);

        return [.. DiffParser.ParseChanges(listing.NameStatus, listing.LineCounts), .. DiffParser.ParseUntracked(listing.Untracked)];
    }

    private async Task<DiffFile> CommittedFileAsync(DiffRepositoryChanges changes, string head, DiffFileEntry entry, CancellationToken cancellationToken)
    {
        if (changes.MergeBase is not { } mergeBase)
        {
            throw new InvalidOperationException($"The repository {changes.Name} has no merge base to read a committed diff against.");
        }

        lock (_gate)
        {
            if (_kept.TryGetValue(changes.Worktree, out Kept? kept) && kept.Is(mergeBase, head) && kept.Diffs.TryGetValue(entry.Path, out DiffFile? known))
            {
                return known;
            }
        }

        long? size = entry.Status == DiffFileStatus.Deleted
            ? await _git.FileSizeAsync(changes.Worktree, mergeBase, entry.Path, cancellationToken).ConfigureAwait(false)
            : await _git.FileSizeAsync(changes.Worktree, head, entry.Path, cancellationToken).ConfigureAwait(false);
        DiffFile file;

        if (NotExpanded(entry, size) is { } why)
        {
            file = new DiffFile(changes.Name, DiffSet.Committed, entry, head, null, DiffBody.Empty, why);
        }
        else
        {
            string diff = await _git.FileDiffAsync(changes.Worktree, mergeBase, head, entry.Path, entry.OldPath, cancellationToken).ConfigureAwait(false);
            DiffBody body = DiffParser.ParseUnified(diff, _limits.MaxRenderedLines);

            file = new DiffFile(changes.Name, DiffSet.Committed, entry, head, null, body, body.IsBinary ? "A binary file: its content is not shown." : null);
        }

        lock (_gate)
        {
            CommittedReads++;

            if (_kept.TryGetValue(changes.Worktree, out Kept? kept) && kept.Is(mergeBase, head))
            {
                if (kept.Diffs.Count >= MaxCachedFiles)
                {
                    kept.Diffs.Clear();
                }

                kept.Diffs[entry.Path] = file;
            }
        }

        return file;
    }

    private async Task<DiffFile> UncommittedFileAsync(DiffRepositoryChanges changes, string head, DiffFileEntry entry, CancellationToken cancellationToken)
    {
        string path = Path.Combine(changes.Worktree, entry.Path);
        byte[]? bytes = null;
        long? size;

        if (entry.Status == DiffFileStatus.Deleted)
        {
            size = await _git.FileSizeAsync(changes.Worktree, head, entry.Path, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            FileInfo info = new(path);

            size = info.Exists ? info.Length : null;
        }

        if (NotExpanded(entry, size) is { } why)
        {
            return new DiffFile(changes.Name, DiffSet.Uncommitted, entry, null, null, DiffBody.Empty, why);
        }

        if (entry.Status != DiffFileStatus.Deleted && size is not null)
        {
            bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        }

        string? hash = bytes is null ? null : Hash(bytes);

        if (entry.IsUntracked)
        {
            if (bytes is null || bytes.AsSpan(0, Math.Min(bytes.Length, BinaryProbeBytes)).Contains((byte)0))
            {
                return new DiffFile(changes.Name, DiffSet.Uncommitted, entry, null, hash, DiffBody.Empty,
                    bytes is null ? "The file is no longer in the worktree." : "A binary file: its content is not shown.");
            }

            return new DiffFile(changes.Name, DiffSet.Uncommitted, entry, null, hash,
                DiffParser.AllAdded(Utf8.GetString(bytes), _limits.MaxRenderedLines), null);
        }

        string diff = await _git.UncommittedFileDiffAsync(changes.Worktree, entry.Path, entry.OldPath, cancellationToken).ConfigureAwait(false);
        DiffBody body = DiffParser.ParseUnified(diff, _limits.MaxRenderedLines);

        return new DiffFile(changes.Name, DiffSet.Uncommitted, entry, null, hash, body, body.IsBinary ? "A binary file: its content is not shown." : null);
    }

    private string? NotExpanded(DiffFileEntry entry, long? size)
    {
        if (entry.IsBinary)
        {
            return "A binary file: its content is not shown.";
        }

        return size > _limits.MaxFileBytes
            ? $"The file is {size} bytes, over the limit of {_limits.MaxFileBytes} bytes set as diffMaxFileBytes: its diff is not read."
            : null;
    }

    private sealed class Kept(string mergeBase, string head, IReadOnlyList<DiffFileEntry> files)
    {
        public IReadOnlyList<DiffFileEntry> Files { get; } = files;

        public Dictionary<string, DiffFile> Diffs { get; } = new(StringComparer.Ordinal);

        public bool Is(string otherMergeBase, string otherHead) => mergeBase == otherMergeBase && head == otherHead;
    }
}
