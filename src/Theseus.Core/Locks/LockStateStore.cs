using System.Text.Json;
using Theseus.Core.Persistence;

namespace Theseus.Core.Locks;

/// <summary>
/// <c>locks.json</c>: every ticket held or waiting, rewritten whole on each change, so a Theseus that restarts resumes
/// exactly where it stopped (Nigel, 2026-10-06). A file that is there but cannot be read fails closed: the book opens
/// with every resource held by "unknown" until the owner releases it (Nigel, 2026-12-01).
/// </summary>
public sealed class LockStateStore
{
    private readonly GuardedFile _file;

    /// <summary>Creates a store over a file.</summary>
    public LockStateStore(string filePath, StoreHealth? health = null)
    {
        FilePath = filePath;
        _file = new GuardedFile(filePath, "the lock state", StoreFailureMode.FailClosed, health);
    }

    /// <summary>Where it is kept.</summary>
    public string FilePath { get; }

    /// <summary>The store's file, with the owner's ways out when it cannot be read.</summary>
    public GuardedFile File => _file;

    /// <summary>Whether the file was there but could not be read, so the book must open with every resource held.</summary>
    public bool WasUnreadable => _file.IsUnreadable;

    /// <summary>Every ticket in the file, in queue order; none when it could not be read.</summary>
    public IReadOnlyList<LockTicket> Load() =>
        _file.Open(text => JsonSerializer.Deserialize<List<LockTicket>>(text, TheseusJson.Readable)) ?? [];

    /// <summary>Replaces the file with these tickets; whether it was saved.</summary>
    public bool Save(IReadOnlyList<LockTicket> tickets) => _file.Write(JsonSerializer.Serialize(tickets, TheseusJson.Readable));
}
