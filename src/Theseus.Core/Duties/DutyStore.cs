using System.Text.Json;
using Theseus.Core.Persistence;

namespace Theseus.Core.Duties;

/// <summary>
/// <c>duties.json</c> in Theseus's data folder: the store of every duty on every card, rewritten whole on each change so
/// duties survive a restart of Theseus or of the machine (Nigel, 2026-11-24). A file that is there but cannot be read
/// opens with no duties and is never saved over until the owner chooses what to do (Nigel, 2026-12-01).
/// </summary>
public sealed class DutyStore
{
    private readonly GuardedFile _file;

    /// <summary>Creates a store over a file.</summary>
    public DutyStore(string filePath, StoreHealth? health = null)
    {
        FilePath = filePath;
        _file = new GuardedFile(filePath, "the duties", StoreFailureMode.ReadOnly, health);
    }

    /// <summary>Where it is kept.</summary>
    public string FilePath { get; }

    /// <summary>The store's file, with the owner's ways out when it cannot be read.</summary>
    public GuardedFile File => _file;

    /// <summary>What the file holds.</summary>
    public DutyFile Load() =>
        _file.Open(text => JsonSerializer.Deserialize<DutyFile>(text, TheseusJson.Readable)) is { } file
            ? new DutyFile(file.Duties ?? [], file.Queue ?? [])
            : DutyFile.Empty;

    /// <summary>Replaces the file; whether it was saved.</summary>
    public bool Save(DutyFile file) => _file.Write(JsonSerializer.Serialize(file, TheseusJson.Readable));
}
