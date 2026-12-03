using Theseus.Model.Persistence;

namespace Theseus.Model.Locks;

/// <summary>
/// <c>locks.json</c>: every ticket held or waiting, rewritten whole on each change, so a Theseus that restarts resumes
/// exactly where it stopped. A file that is there but cannot be read fails closed: the book opens
/// with every resource held by "unknown" until the owner releases it.
/// </summary>
public sealed class LockStateStore
{
    private readonly JsonDocumentStore<List<LockTicket>> _store;

    /// <summary>Creates a store over a file.</summary>
    public LockStateStore(string filePath, StoreHealth? health = null)
    {
        FilePath = filePath;
        _store = new JsonDocumentStore<List<LockTicket>>(filePath, "the lock state", StoreFailureMode.FailClosed, health);
    }

    /// <summary>Where it is kept.</summary>
    public string FilePath { get; }


    /// <summary>Whether the file was there but could not be read, so the book must open with every resource held.</summary>
    public bool WasUnreadable => _store.IsUnreadable;

    /// <summary>Every ticket in the file, in queue order; none when it could not be read.</summary>
    public IReadOnlyList<LockTicket> Load() =>
        _store.Load() ?? [];

    /// <summary>Replaces the file with these tickets; whether it was saved.</summary>
    public bool Save(IReadOnlyList<LockTicket> tickets) => _store.Save([.. tickets]);
}
