using System.Collections.Concurrent;
using System.Text;
using Theseus.Core.Pack;

namespace Theseus.Core.Locks;

/// <summary>
/// The state of every lock in one file, changed only under a gate: one writer at a time in this
/// process, and an exclusive gate file across processes. The file is replaced whole, so the guard
/// hook, reading without the gate, sees either the old state or the new one.
/// </summary>
public sealed class LockStore
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);

    private static readonly TimeSpan GateTimeout = TimeSpan.FromSeconds(10);

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly LockPaths _paths;
    private readonly IReadOnlyList<PackLock> _definitions;

    public LockStore(LockPaths paths, IReadOnlyList<PackLock> definitions)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(definitions);

        _paths = paths;
        _definitions = definitions;
    }

    public LockPaths Paths => _paths;

    public IReadOnlyList<PackLock> Definitions => _definitions;

    public IReadOnlyList<string> Names => [.. _definitions.Select(definition => definition.Name)];

    /// <summary>
    /// Writes the definitions for the guard, and brings the state file into line with them: a lock it
    /// lacks is added free, a lock no longer defined is removed. A state file that cannot be read is
    /// left exactly as it is, since replacing it would free locks that may be held.
    /// </summary>
    /// <returns>What was changed or left alone, one line each, for the log.</returns>
    public async Task<IReadOnlyList<string>> PrepareAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_paths.Folder);
        Replace(_paths.DefinitionsFile, LockFiles.DefinitionsJson(_definitions));

        List<string> notes = [];

        using IDisposable gate = await EnterAsync(cancellationToken).ConfigureAwait(false);

        IReadOnlyList<LockState> current;

        if (!File.Exists(_paths.StateFile))
        {
            current = [];
        }
        else
        {
            try
            {
                current = LockFiles.ReadState(_paths.StateFile);
            }
            catch (LockFileException exception)
            {
                notes.Add($"Left the lock state alone: {exception.Message}");

                return notes;
            }
        }

        List<LockState> next = [];

        foreach (PackLock definition in _definitions)
        {
            LockState? existing = current.FirstOrDefault(state => Same(state.Name, definition.Name));

            if (existing is null)
            {
                notes.Add($"Lock {definition.Name} is new and free");
            }

            next.Add(existing is null ? LockState.Free(definition.Name) : existing with { Name = definition.Name });
        }

        foreach (LockState dropped in current.Where(state => !_definitions.Any(definition => Same(definition.Name, state.Name))))
        {
            notes.Add(dropped.Holder is { } holder
                ? $"Lock {dropped.Name} is no longer defined by the pack and was removed while held by card {holder.CardKey}"
                : $"Lock {dropped.Name} is no longer defined by the pack and was removed");
        }

        Replace(_paths.StateFile, LockFiles.StateJson(next));

        return notes;
    }

    /// <exception cref="LockFileException">The state file cannot be read.</exception>
    public Task<IReadOnlyList<LockState>> ReadAsync(CancellationToken cancellationToken) =>
        Task.Run(() => Ordered(LockFiles.ReadState(_paths.StateFile)), cancellationToken);

    /// <summary>
    /// Reads the named lock, lets <paramref name="change"/> decide, and writes the lock back if it
    /// returned a different state, all under the gate.
    /// </summary>
    /// <exception cref="LockFileException">The state file cannot be read, or does not hold the lock.</exception>
    public Task<(LockState Before, LockState After, T Result)> ChangeAsync<T>(
        string name, Func<LockState, (LockState After, T Result)> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);

        return Task.Run(() => ChangeUnderGateAsync(name, change, cancellationToken), cancellationToken);
    }

    private async Task<(LockState Before, LockState After, T Result)> ChangeUnderGateAsync<T>(
        string name, Func<LockState, (LockState After, T Result)> change, CancellationToken cancellationToken)
    {
        using IDisposable gate = await EnterAsync(cancellationToken).ConfigureAwait(false);

        List<LockState> locks = [.. LockFiles.ReadState(_paths.StateFile)];
        int index = locks.FindIndex(state => Same(state.Name, name));

        if (index < 0)
        {
            throw new LockFileException(_paths.StateFile, $"the lock state file {_paths.StateFile} holds no lock named {name}");
        }

        LockState before = locks[index];
        (LockState after, T result) = change(before);

        if (!ReferenceEquals(after, before))
        {
            locks[index] = after;
            Replace(_paths.StateFile, LockFiles.StateJson(locks));
        }

        return (before, after, result);
    }

    public PackLock? Find(string? name) =>
        name is null ? null : _definitions.FirstOrDefault(definition => Same(definition.Name, name));

    private IReadOnlyList<LockState> Ordered(IReadOnlyList<LockState> locks) =>
    [
        .. _definitions
            .Select(definition => locks.FirstOrDefault(state => Same(state.Name, definition.Name)))
            .OfType<LockState>(),
    ];

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private async Task<IDisposable> EnterAsync(CancellationToken cancellationToken)
    {
        SemaphoreSlim local = Gates.GetOrAdd(Path.GetFullPath(_paths.StateFile), _ => new SemaphoreSlim(1, 1));

        await local.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            Directory.CreateDirectory(_paths.Folder);
            DateTimeOffset giveUp = DateTimeOffset.UtcNow + GateTimeout;

            while (true)
            {
                try
                {
                    FileStream shared = new(_paths.StateGateFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

                    return new Gate(local, shared);
                }
                catch (IOException) when (DateTimeOffset.UtcNow < giveUp)
                {
                    await Task.Delay(10, cancellationToken).ConfigureAwait(false);
                }
                catch (IOException exception)
                {
                    throw new IOException(
                        $"Another process has held the lock state gate {_paths.StateGateFile} for over {GateTimeout.TotalSeconds:0} seconds.",
                        exception);
                }
            }
        }
        catch
        {
            local.Release();

            throw;
        }
    }

    /// <summary>
    /// Replaces a file through a temporary name of its own. A reader holding the old file open can
    /// refuse the replace for a moment, so it is tried again briefly before failing.
    /// </summary>
    private static void Replace(string path, string contents)
    {
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";

        File.WriteAllText(temporary, contents, Utf8);

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temporary, path, overwrite: true);

                return;
            }
            catch (Exception exception) when ((exception is IOException or UnauthorizedAccessException) && attempt < 50)
            {
                Thread.Sleep(10);
            }
            catch
            {
                File.Delete(temporary);

                throw;
            }
        }
    }

    private sealed class Gate(SemaphoreSlim local, FileStream shared) : IDisposable
    {
        public void Dispose()
        {
            shared.Dispose();
            local.Release();
        }
    }
}
