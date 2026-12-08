using Theseus.Core.Abstractions;

namespace Theseus.Core.Transcripts;

/// <summary>
/// The one reader of Claude Code transcripts. Later features subscribe an
/// <see cref="ITranscriptObserver"/> rather than opening transcript files themselves, so each byte
/// is read once per pass however many features watch it.
/// </summary>
public sealed class TranscriptFollower : ITranscriptFollower
{
    private readonly TranscriptLocator _locator;
    private readonly TranscriptOffsetStore _store;
    private readonly Func<string, Stream> _openRead;
    private readonly Lock _gate = new();
    private readonly HashSet<string> _followed = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ITranscriptObserver> _observers = [];
    private readonly SemaphoreSlim _pass = new(1, 1);
    private TranscriptOffsets? _offsets;

    public TranscriptFollower(TheseusPaths paths, string offsetsFile)
        : this(paths.ProjectsDirectory, offsetsFile, OpenShared)
    {
    }

    /// <param name="openRead">Opens a file for reading; tests pass one that counts the bytes read.</param>
    public TranscriptFollower(string projectsDirectory, string offsetsFile, Func<string, Stream> openRead)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectsDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(offsetsFile);
        ArgumentNullException.ThrowIfNull(openRead);

        _locator = new TranscriptLocator(projectsDirectory);
        _store = new TranscriptOffsetStore(offsetsFile);
        _openRead = openRead;
    }

    public static Stream OpenShared(string path) =>
        new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 1, FileOptions.Asynchronous | FileOptions.SequentialScan);

    public void Follow(string sessionId)
    {
        ValidateSessionId(sessionId);
        lock (_gate)
        {
            _followed.Add(sessionId);
        }
    }

    public void Unfollow(string sessionId)
    {
        ValidateSessionId(sessionId);
        lock (_gate)
        {
            _followed.Remove(sessionId);
        }

        _locator.Forget(sessionId);
    }

    public void Subscribe(ITranscriptObserver observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        lock (_gate)
        {
            _observers.Add(observer);
        }
    }

    public async Task<TranscriptPass> PumpAsync(CancellationToken cancellationToken)
    {
        await _pass.WaitAsync(cancellationToken);
        try
        {
            return await Task.Run(() => PassAsync(cancellationToken), cancellationToken);
        }
        finally
        {
            _pass.Release();
        }
    }

    public async Task ReplayAsync(
        string sessionId, ITranscriptObserver observer, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        ValidateSessionId(sessionId);
        ArgumentNullException.ThrowIfNull(observer);

        await Task.Run(async () =>
        {
            long done = 0;
            foreach (TranscriptFile file in _locator.Enumerate(sessionId))
            {
                ReplaySink sink = new(file.Source, observer, progress, done);
                TranscriptReadOutcome outcome = await TranscriptLineReader.ReadAsync(_openRead, file.Source.Path, 0, sink, cancellationToken);
                done += outcome.EndOffset;
                progress?.Report(done);

                if (file.MetaPath is { } metaPath && File.Exists(metaPath)
                    && await SubAgentMetaReader.ReadAsync(_openRead, metaPath, file.Source.AgentId!, cancellationToken) is { } meta)
                {
                    observer.OnSubAgentMeta(file.Source, meta);
                }
            }
        }, cancellationToken);
    }

    private async Task<TranscriptPass> PassAsync(CancellationToken cancellationToken)
    {
        TranscriptOffsets offsets = _offsets ??= await _store.LoadAsync(cancellationToken);

        string[] sessions;
        ITranscriptObserver[] observers;
        lock (_gate)
        {
            sessions = [.. _followed];
            observers = [.. _observers];
        }

        PassState state = new(observers);
        try
        {
            foreach (string sessionId in sessions)
            {
                foreach (TranscriptFile file in _locator.Enumerate(sessionId))
                {
                    await FollowFileAsync(file.Source, offsets, state, cancellationToken);
                    if (file.MetaPath is { } metaPath)
                    {
                        await FollowMetaAsync(file.Source, metaPath, offsets, state, cancellationToken);
                    }
                }
            }
        }
        finally
        {
            if (offsets.IsDirty)
            {
                _store.Save(offsets);
            }
        }

        TranscriptPass pass = state.ToPass();
        if (state.Failures.Count > 0)
        {
            throw new TranscriptObserverException(pass, state.Failures);
        }

        return pass;
    }

    private async Task FollowFileAsync(
        TranscriptSource source, TranscriptOffsets offsets, PassState state, CancellationToken cancellationToken)
    {
        FileInfo info = new(source.Path);
        if (!info.Exists)
        {
            return;
        }

        long length = info.Length;
        DateTime written = info.LastWriteTimeUtc;
        offsets.Files.TryGetValue(source.Path, out TranscriptFileOffset? stored);

        if (stored is not null && stored.Length == length && stored.LastWriteUtc == written)
        {
            return;
        }

        long start = 0;
        if (stored is not null)
        {
            if (length < stored.Offset)
            {
                state.Restart(source, TranscriptRestartReason.Truncated);
            }
            else if (await IdentityAsync(source.Path, stored.Offset, state, cancellationToken) != stored.Identity)
            {
                state.Restart(source, TranscriptRestartReason.Replaced);
            }
            else
            {
                start = stored.Offset;
            }
        }

        long end = start;
        if (length > start)
        {
            CountingSink sink = new(source, state);
            TranscriptReadOutcome outcome = await TranscriptLineReader.ReadAsync(_openRead, source.Path, start, sink, cancellationToken);
            state.FileRead(outcome);
            end = outcome.EndOffset;
        }

        string identity = stored is not null && start == end && end == stored.Offset
            ? stored.Identity
            : await IdentityAsync(source.Path, end, state, cancellationToken) ?? string.Empty;
        offsets.Files[source.Path] = new TranscriptFileOffset(end, length, written, identity);
        offsets.IsDirty = true;
    }

    private async Task FollowMetaAsync(
        TranscriptSource source, string metaPath, TranscriptOffsets offsets, PassState state, CancellationToken cancellationToken)
    {
        FileInfo info = new(metaPath);
        if (!info.Exists)
        {
            return;
        }

        TranscriptMetaStamp stamp = new(info.Length, info.LastWriteTimeUtc);
        if (offsets.Metas.TryGetValue(metaPath, out TranscriptMetaStamp? stored) && stored == stamp)
        {
            return;
        }

        if (await SubAgentMetaReader.ReadAsync(_openRead, metaPath, source.AgentId!, cancellationToken) is not { } meta)
        {
            return;
        }

        state.Meta(source, meta);
        offsets.Metas[metaPath] = stamp;
        offsets.IsDirty = true;
    }

    private async Task<string?> IdentityAsync(string path, long offset, PassState state, CancellationToken cancellationToken)
    {
        (string? identity, int bytesRead) = await TranscriptFileIdentity.ComputeAsync(_openRead, path, offset, cancellationToken);
        state.IdentityRead(bytesRead);

        return identity;
    }

    private static void ValidateSessionId(string sessionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        if (sessionId is "." or ".." || sessionId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || sessionId.Contains(Path.DirectorySeparatorChar) || sessionId.Contains(Path.AltDirectorySeparatorChar))
        {
            throw new ArgumentException($"'{sessionId}' is not a session id: it must be a plain file name.", nameof(sessionId));
        }
    }

    private sealed class PassState(ITranscriptObserver[] observers)
    {
        private int _filesRead;
        private long _bytesRead;
        private int _lines;
        private int _malformed;
        private int _restarts;
        private int _metas;

        public List<TranscriptObserverFailure> Failures { get; } = [];

        public void FileRead(TranscriptReadOutcome outcome)
        {
            _filesRead++;
            _bytesRead += outcome.BytesRead;
        }

        public void IdentityRead(int bytesRead) => _bytesRead += bytesRead;

        public void Lines(TranscriptSource source, IReadOnlyList<TranscriptLine> lines)
        {
            _lines += lines.Count;
            Notify(source, observer => observer.OnLines(source, lines));
        }

        public void Malformed(TranscriptSource source, long byteOffset)
        {
            _malformed++;
            Notify(source, observer => observer.OnMalformedLine(source, byteOffset));
        }

        public void Restart(TranscriptSource source, TranscriptRestartReason reason)
        {
            _restarts++;
            Notify(source, observer => observer.OnRestarted(source, reason));
        }

        public void Meta(TranscriptSource source, SubAgentMeta meta)
        {
            _metas++;
            Notify(source, observer => observer.OnSubAgentMeta(source, meta));
        }

        public TranscriptPass ToPass() => new(_filesRead, _bytesRead, _lines, _malformed, _restarts, _metas);

        private void Notify(TranscriptSource source, Action<ITranscriptObserver> call)
        {
            foreach (ITranscriptObserver observer in observers)
            {
                try
                {
                    call(observer);
                }
                catch (Exception exception)
                {
                    Failures.Add(new TranscriptObserverFailure(observer, source, exception));
                }
            }
        }
    }

    private sealed class CountingSink(TranscriptSource source, PassState state) : ITranscriptLineSink
    {
        public void Lines(IReadOnlyList<TranscriptLine> lines, long endOffset) => state.Lines(source, lines);

        public void Malformed(long byteOffset, long endOffset) => state.Malformed(source, byteOffset);
    }

    private sealed class ReplaySink(TranscriptSource source, ITranscriptObserver observer, IProgress<long>? progress, long before)
        : ITranscriptLineSink
    {
        public void Lines(IReadOnlyList<TranscriptLine> lines, long endOffset)
        {
            observer.OnLines(source, lines);
            progress?.Report(before + endOffset);
        }

        public void Malformed(long byteOffset, long endOffset) => observer.OnMalformedLine(source, byteOffset);
    }
}
