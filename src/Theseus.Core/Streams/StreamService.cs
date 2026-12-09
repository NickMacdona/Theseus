using System.Collections.Concurrent;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;
using Theseus.Core.Domain;

namespace Theseus.Core.Streams;

/// <summary>
/// Everything the stream feature does to disk and git: reading and writing card streams, making
/// worktrees, reading their state, and removing the clean ones the owner ticks. Every git call
/// runs off the UI thread; status reads are bounded in number and time.
/// </summary>
public sealed class StreamService
{
    public const string MadeKind = "stream.worktree-made";

    public const string RemovedKind = "stream.worktree-removed";

    public const int MaxConcurrentGit = 4;

    public static readonly TimeSpan StateTimeout = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan CloneListLifetime = TimeSpan.FromMinutes(1);

    private readonly StreamSetup.Ready _setup;
    private readonly IGitRunner _git;
    private readonly ICardDataStore _data;
    private readonly ICardLog _log;
    private readonly Func<DateTimeOffset> _now;
    private readonly WorktreePreparer _preparer;
    private readonly SemaphoreSlim _gitSlots = new(MaxConcurrentGit, MaxConcurrentGit);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _cardGates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Task> _preparing = new(StringComparer.OrdinalIgnoreCase);
    private (DateTimeOffset At, IReadOnlyList<CloneInfo> Clones)? _clones;

    public StreamService(StreamSetup.Ready setup, IGitRunner git, ICardDataStore data, ICardLog log, StreamBook book,
        Func<DateTimeOffset> now)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(git);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(now);

        _setup = setup;
        _git = git;
        _data = data;
        _log = log;
        Book = book;
        _now = now;
        _preparer = new WorktreePreparer(git);
    }

    public StreamBook Book { get; }

    public StreamSetup.Ready Setup => _setup;

    /// <summary>Raised from a worker thread after a background preparation finishes, so the board can refresh.</summary>
    public event Action<string>? Prepared;

    public string WorktreeFor(string cardKey, string repo) => StreamPaths.Worktree(_setup.WorktreesDirectory, cardKey, repo);

    public string SuggestedBranch(string cardKey) => StreamPaths.SuggestedBranch(_setup.BranchPrefix, cardKey);

    public static async Task<IReadOnlyDictionary<string, CardStream>> ReadStreamsAsync(ICardDataStore data, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);

        Dictionary<string, CardStream> streams = new(StringComparer.OrdinalIgnoreCase);

        foreach (string key in await data.CardsWithAsync(CardStream.Section, cancellationToken).ConfigureAwait(false))
        {
            if (await data.ReadAsync<CardStream>(key, CardStream.Section, cancellationToken).ConfigureAwait(false) is { } stream)
            {
                streams[key] = stream;
            }
        }

        return streams;
    }

    public async Task LoadStreamsAsync(CancellationToken cancellationToken) =>
        Book.SetStreams(await ReadStreamsAsync(_data, cancellationToken).ConfigureAwait(false));

    /// <summary>The folders under the clones folder that hold a <c>.git</c>, cached for a minute.</summary>
    public async Task<IReadOnlyList<CloneInfo>> ClonesAsync(CancellationToken cancellationToken)
    {
        if (_clones is { } cached && _now() - cached.At < CloneListLifetime)
        {
            return cached.Clones;
        }

        string root = _setup.ClonesDirectory;
        IReadOnlyList<CloneInfo> clones = await Task.Run<IReadOnlyList<CloneInfo>>(() =>
        [
            .. Directory.EnumerateDirectories(root)
                .Where(folder => Directory.Exists(Path.Combine(folder, ".git")) || File.Exists(Path.Combine(folder, ".git")))
                .Select(folder => new CloneInfo(Path.GetFileName(folder), folder))
                .OrderBy(clone => clone.Name, StringComparer.OrdinalIgnoreCase),
        ], cancellationToken).ConfigureAwait(false);

        _clones = (_now(), clones);

        return clones;
    }

    /// <summary>
    /// Records the card's branch and repositories, then makes their worktrees. Decides once, here,
    /// whether the card's sessions start in its first worktree.
    /// </summary>
    /// <exception cref="StreamRefusedException">The change is not allowed; nothing was written.</exception>
    public async Task<PrepareOutcome> SaveAsync(Workstream card, string branch, IReadOnlyList<string> repoNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(repoNames);

        branch = branch?.Trim() ?? string.Empty;

        if (branch.Length == 0)
        {
            throw new StreamRefusedException("The branch name is empty.");
        }

        if (repoNames.Count == 0)
        {
            throw new StreamRefusedException("No repository is ticked.");
        }

        SemaphoreSlim gate = GateFor(card.Key);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            CardStream? existing = await _data.ReadAsync<CardStream>(card.Key, CardStream.Section, cancellationToken).ConfigureAwait(false);
            IReadOnlyList<StreamRepo> made = existing is null ? [] : await MadeAsync(existing, cancellationToken).ConfigureAwait(false);

            if (existing is not null && made.Count > 0 && existing.Branch != branch)
            {
                throw new StreamRefusedException(
                    $"The branch is {existing.Branch} and its worktrees exist, so it cannot be renamed to {branch}.");
            }

            if (made.FirstOrDefault(repo => !repoNames.Contains(repo.Name, StringComparer.OrdinalIgnoreCase)) is { } dropped)
            {
                throw new StreamRefusedException(
                    $"{dropped.Name} has a worktree at {dropped.Worktree}. Remove it with Remove worktrees before unticking it.");
            }

            IReadOnlyList<CloneInfo> clones = await ClonesAsync(cancellationToken).ConfigureAwait(false);
            List<StreamRepo> repos = [];

            foreach (string name in repoNames)
            {
                CloneInfo clone = clones.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
                                  ?? throw new StreamRefusedException($"{name} is not a clone in {_setup.ClonesDirectory}.");

                if (!await _git.IsValidBranchNameAsync(clone.Path, branch, cancellationToken).ConfigureAwait(false))
                {
                    throw new StreamRefusedException($"'{branch}' is not a valid branch name.");
                }

                string? remote = await _git.RemoteUrlAsync(clone.Path, cancellationToken).ConfigureAwait(false);
                repos.Add(new StreamRepo(clone.Name, remote, WorktreeFor(card.Key, clone.Name)));
            }

            string? workingDirectory = existing?.WorkingDirectory
                                       ?? (card.LastSessionId is null
                                           && StreamPaths.IsSharedWorkingDirectory(card, Book.Cards, _setup.ClonesDirectory)
                                           ? repos[0].Worktree
                                           : null);

            CardStream stream = new(branch, repos) { WorkingDirectory = workingDirectory };

            await _data.WriteAsync(card.Key, CardStream.Section, stream, cancellationToken).ConfigureAwait(false);
            Book.PutStream(card.Key, stream);
        }
        finally
        {
            gate.Release();
        }

        return await PrepareAsync(card.Key, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Makes sure every repository of the card's stream has its worktree on the card's branch.</summary>
    public async Task<PrepareOutcome> PrepareAsync(string cardKey, CancellationToken cancellationToken)
    {
        SemaphoreSlim gate = GateFor(cardKey);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            CardStream stream = Book.Stream(cardKey)
                                ?? await _data.ReadAsync<CardStream>(cardKey, CardStream.Section, cancellationToken).ConfigureAwait(false)
                                ?? throw new StreamRefusedException($"{cardKey} has no stream.");

            PreparedOrProblem[] results = await Task.WhenAll(stream.Repos.Select(repo =>
                PrepareOneAsync(cardKey, stream.Branch, repo, cancellationToken))).ConfigureAwait(false);

            List<PreparedWorktree> ready = [.. results.Where(result => result.Prepared is not null).Select(result => result.Prepared!)];
            List<string> problems = [.. results.Where(result => result.Problem is not null).Select(result => result.Problem!)];

            foreach (PreparedWorktree worktree in ready.Where(worktree => worktree.Origin != WorktreeOrigin.AlreadyThere))
            {
                await _log.AppendAsync(cardKey, new CardLogEntry(_now(), MadeKind,
                    $"Made the worktree of {worktree.Repo} at {worktree.Path} on {worktree.Branch} ({Describe(worktree)}).",
                    null, worktree.Path), cancellationToken).ConfigureAwait(false);
            }

            Book.SetProblem(cardKey, problems.Count == 0 ? null : string.Join(" ", problems));

            return new PrepareOutcome(ready, problems);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Starts a preparation the caller does not wait for; one at a time per card. What it found is
    /// in <see cref="Book"/>, and <see cref="Prepared"/> is raised when it ends.
    /// </summary>
    public void PrepareInBackground(string cardKey)
    {
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        if (!_preparing.TryAdd(cardKey, done.Task))
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await PrepareAsync(cardKey, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                // Nobody awaits this run, so the problem goes where the owner looks: the card's stream section and the notice strip.
                TheseusLog.Warning(exception, "The worktrees of {Card} could not be made", cardKey);
                Book.SetProblem(cardKey, exception.Message);
            }
            finally
            {
                _preparing.TryRemove(cardKey, out _);
                done.SetResult();
                Prepared?.Invoke(cardKey);
            }
        });
    }

    public bool IsPreparing(string cardKey) => _preparing.ContainsKey(cardKey);

    /// <summary>Reads the state of each worktree, at most <see cref="MaxConcurrentGit"/> at a time, each within <see cref="StateTimeout"/>.</summary>
    public async Task<IReadOnlyList<WorktreeState>> ReadStatesAsync(IEnumerable<string> worktrees, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktrees);

        WorktreeState[] states = await Task.WhenAll(worktrees
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(worktree => ReadStateAsync(worktree, cancellationToken))).ConfigureAwait(false);

        foreach (WorktreeState state in states)
        {
            Book.PutState(state);
        }

        return states;
    }

    /// <summary>Each of the card's worktrees, with whether it may be removed and, if not, why.</summary>
    public async Task<IReadOnlyList<RemovalCandidate>> RemovalCandidatesAsync(string cardKey, CancellationToken cancellationToken)
    {
        CardStream? stream = Book.Stream(cardKey);

        if (stream is null)
        {
            return [];
        }

        IReadOnlyList<WorktreeState> states = await ReadStatesAsync(stream.Repos.Select(repo => repo.Worktree), cancellationToken).ConfigureAwait(false);

        return [.. stream.Repos.Select(repo =>
        {
            WorktreeState state = states.First(candidate => StreamPaths.Same(candidate.Path, repo.Worktree));

            return new RemovalCandidate(repo.Name, repo.Worktree, state,
                StartsSessions(stream, repo.Worktree) ?? RefusalFor(state, ActiveOthersListing(repo.Worktree, cardKey)));
        })];
    }

    /// <summary>
    /// Removes the ticked worktrees of a card that are clean and listed by no other card on the board,
    /// and drops them from its stream. Never deletes a branch, so every commit stays.
    /// </summary>
    public async Task<RemovalOutcome> RemoveAsync(string cardKey, IReadOnlyList<string> worktrees, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktrees);

        SemaphoreSlim gate = GateFor(cardKey);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            CardStream? stream = Book.Stream(cardKey);
            List<string> removed = [];
            List<string> kept = [];

            foreach (string worktree in worktrees)
            {
                if (stream is not null && !stream.Lists(worktree))
                {
                    kept.Add($"{worktree} is not one of {cardKey}'s worktrees.");

                    continue;
                }

                if (stream is not null && StartsSessions(stream, worktree) is { } starts)
                {
                    kept.Add($"{worktree} {starts}.");

                    continue;
                }

                if (await RemoveOneAsync(cardKey, worktree, cardKey, cancellationToken).ConfigureAwait(false) is { } refusal)
                {
                    kept.Add(refusal);
                }
                else
                {
                    removed.Add(worktree);
                }
            }

            if (stream is not null && removed.Count > 0)
            {
                CardStream left = stream with
                {
                    Repos = [.. stream.Repos.Where(repo => !removed.Any(path => StreamPaths.Same(path, repo.Worktree)))],
                };

                await _data.WriteAsync(cardKey, CardStream.Section, left, cancellationToken).ConfigureAwait(false);
                Book.PutStream(cardKey, left);
            }

            return new RemovalOutcome(removed, kept);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Worktrees in the worktrees folder that no card on the board lists: their card was archived or
    /// deleted, or they were made by hand. Nothing is removed until the owner ticks one.
    /// </summary>
    public async Task<IReadOnlyList<OrphanWorktree>> OrphansAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Workstream> cards = Book.Cards;
        IReadOnlyDictionary<string, CardStream> streams = Book.Streams;
        string root = _setup.WorktreesDirectory;

        return await Task.Run<IReadOnlyList<OrphanWorktree>>(() =>
        {
            List<OrphanWorktree> orphans = [];

            foreach (string cardFolder in Directory.EnumerateDirectories(root))
            {
                cancellationToken.ThrowIfCancellationRequested();

                string key = Path.GetFileName(cardFolder);
                Workstream? card = cards.FirstOrDefault(candidate => string.Equals(candidate.Key, key, StringComparison.OrdinalIgnoreCase));

                foreach (string worktree in Directory.EnumerateDirectories(cardFolder))
                {
                    string? why = card switch
                    {
                        null => $"no card {key} is on the board",
                        { IsArchived: true } => $"{key} is archived",
                        _ when streams.GetValueOrDefault(card.Key)?.Lists(worktree) != true => $"{key} does not list it",
                        _ => null,
                    };

                    if (why is not null)
                    {
                        orphans.Add(new OrphanWorktree(key, Path.GetFileName(worktree), Path.GetFullPath(worktree), why));
                    }
                }
            }

            return orphans;
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RemovalCandidate>> OrphanCandidatesAsync(IReadOnlyList<OrphanWorktree> orphans, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orphans);

        IReadOnlyList<WorktreeState> states = await ReadStatesAsync(orphans.Select(orphan => orphan.Path), cancellationToken).ConfigureAwait(false);

        return [.. orphans.Select(orphan =>
        {
            WorktreeState state = states.First(candidate => StreamPaths.Same(candidate.Path, orphan.Path));

            return new RemovalCandidate(orphan.Repo, orphan.Path, state, RefusalFor(state, ActiveOthersListing(orphan.Path, null)));
        })];
    }

    /// <summary>Removes ticked orphans that are clean, and drops each from the archived card that still lists it.</summary>
    public async Task<RemovalOutcome> RemoveOrphansAsync(IReadOnlyList<OrphanWorktree> orphans, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orphans);

        List<string> removed = [];
        List<string> kept = [];

        foreach (OrphanWorktree orphan in orphans)
        {
            if (await RemoveOneAsync(orphan.CardKey, orphan.Path, null, cancellationToken).ConfigureAwait(false) is { } refusal)
            {
                kept.Add(refusal);

                continue;
            }

            removed.Add(orphan.Path);

            foreach (string owner in Book.OthersListing(orphan.Path, null))
            {
                if (Book.Stream(owner) is { } stream)
                {
                    CardStream left = stream with { Repos = [.. stream.Repos.Where(repo => !StreamPaths.Same(repo.Worktree, orphan.Path))] };
                    await _data.WriteAsync(owner, CardStream.Section, left, cancellationToken).ConfigureAwait(false);
                    Book.PutStream(owner, left);
                }
            }
        }

        return new RemovalOutcome(removed, kept);
    }

    private static string? StartsSessions(CardStream stream, string worktree) =>
        StreamPaths.Same(stream.WorkingDirectory, worktree)
            ? "kept: the card's sessions start in it, and would not resume without it. Archive the card first; it is then listed under orphaned worktrees"
            : null;

    private static string? RefusalFor(WorktreeState state, IReadOnlyList<string> othersListing)
    {
        if (othersListing.Count > 0)
        {
            return $"kept: the card {string.Join(", ", othersListing)} also lists it";
        }

        if (!state.Exists)
        {
            return null;
        }

        if (!state.IsKnown || state.Status is null)
        {
            return $"kept: its state is not known ({state.Unknown ?? "not read"})";
        }

        return state.Status.IsClean ? null : $"kept: it has {state.Status}, which removing it would lose";
    }

    private static string Describe(PreparedWorktree worktree) => worktree.Origin switch
    {
        WorktreeOrigin.LocalBranch => "the branch already existed here",
        WorktreeOrigin.RemoteBranch => $"tracking {GitCommands.Remote}/{worktree.Branch}",
        WorktreeOrigin.NewFromTrunk => $"a new branch from the fetched {GitCommands.Remote}/{worktree.Trunk}",
        _ => "already there",
    };

    private IReadOnlyList<string> ActiveOthersListing(string worktree, string? exceptCardKey) =>
        [.. Book.OthersListing(worktree, exceptCardKey).Where(key => Book.Card(key) is { IsArchived: false })];

    /// <returns>Null when removed; otherwise why it was kept.</returns>
    private async Task<string?> RemoveOneAsync(string logCardKey, string worktree, string? exceptCardKey, CancellationToken cancellationToken)
    {
        IReadOnlyList<WorktreeState> states = await ReadStatesAsync([worktree], cancellationToken).ConfigureAwait(false);
        WorktreeState state = states[0];

        if (RefusalFor(state, ActiveOthersListing(worktree, exceptCardKey)) is { } refusal)
        {
            return $"{worktree} {refusal}.";
        }

        if (state.Exists)
        {
            try
            {
                string clone = await _git.CloneOfAsync(worktree, cancellationToken).ConfigureAwait(false);
                await _git.RemoveWorktreeAsync(clone, worktree, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is GitCommandException or GitTimeoutException)
            {
                return $"{worktree} kept: git would not remove it: {exception.Message}";
            }

            TryRemoveEmptyFolder(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(worktree)));
        }

        Book.PutState(WorktreeState.Missing(worktree));
        await _log.AppendAsync(logCardKey, new CardLogEntry(_now(), RemovedKind,
            state.Exists
                ? $"Removed the clean worktree {worktree} ({state.Branch ?? "detached"}). Its branch was kept."
                : $"Forgot the worktree {worktree}, which was no longer there.",
            null, worktree), cancellationToken).ConfigureAwait(false);

        return null;
    }

    private void TryRemoveEmptyFolder(string? folder)
    {
        if (folder is null || !StreamPaths.IsWithin(folder, _setup.WorktreesDirectory) || StreamPaths.Same(folder, _setup.WorktreesDirectory))
        {
            return;
        }

        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder, recursive: false);
            }
        }
        catch (IOException exception)
        {
            TheseusLog.Information("The empty folder {Folder} was left in place: {Reason}", folder, exception.Message);
        }
    }

    private async Task<IReadOnlyList<StreamRepo>> MadeAsync(CardStream stream, CancellationToken cancellationToken) =>
        [.. (await ReadStatesAsync(stream.Repos.Select(repo => repo.Worktree), cancellationToken).ConfigureAwait(false))
            .Where(state => state.Exists)
            .Select(state => stream.Repos.First(repo => StreamPaths.Same(repo.Worktree, state.Path)))];

    private async Task<PreparedOrProblem> PrepareOneAsync(string cardKey, string branch, StreamRepo repo, CancellationToken cancellationToken)
    {
        string clone = Path.Combine(_setup.ClonesDirectory, repo.Name);

        try
        {
            PreparedWorktree prepared = await _preparer.PrepareAsync(clone, repo.Name, repo.Worktree, branch, _setup.TrunkNames, cancellationToken)
                .ConfigureAwait(false);

            await ReadStatesAsync([repo.Worktree], cancellationToken).ConfigureAwait(false);

            return new PreparedOrProblem(prepared, null);
        }
        catch (Exception exception) when (exception is StreamRefusedException or GitCommandException or GitTimeoutException)
        {
            TheseusLog.Warning("The worktree of {Repo} for {Card} was not made: {Reason}", repo.Name, cardKey, exception.Message);
            await ReadStatesAsync([repo.Worktree], cancellationToken).ConfigureAwait(false);

            return new PreparedOrProblem(null, exception.Message);
        }
    }

    private async Task<WorktreeState> ReadStateAsync(string worktree, CancellationToken cancellationToken)
    {
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(worktree));

        if (!await Task.Run(() => Directory.Exists(path), cancellationToken).ConfigureAwait(false))
        {
            return WorktreeState.Missing(path);
        }

        await _gitSlots.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(StateTimeout);

            string? branch = await _git.CurrentBranchAsync(path, limit.Token).ConfigureAwait(false);
            WorktreeStatus status = await _git.StatusAsync(path, limit.Token).ConfigureAwait(false);
            AheadBehind? counts = await _git.AheadBehindAsync(path, limit.Token).ConfigureAwait(false);

            return new WorktreeState(path, true, branch, status, counts, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new WorktreeState(path, true, null, null, null, $"git took longer than {StateTimeout.TotalSeconds:0} seconds");
        }
        catch (Exception exception) when (exception is GitCommandException or GitTimeoutException)
        {
            return new WorktreeState(path, true, null, null, null, exception.Message);
        }
        finally
        {
            _gitSlots.Release();
        }
    }

    private SemaphoreSlim GateFor(string cardKey) => _cardGates.GetOrAdd(cardKey, _ => new SemaphoreSlim(1, 1));

    private sealed record PreparedOrProblem(PreparedWorktree? Prepared, string? Problem);
}
