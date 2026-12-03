using Theseus.Model.Persistence;

namespace Theseus.Model.Duties;

/// <summary>
/// <c>duties.json</c> in Theseus's data folder: the store of every duty on every card, rewritten whole on each change so
/// duties survive a restart of Theseus or of the machine. A file that is there but cannot be read
/// opens with no duties and is never saved over until the owner chooses what to do.
/// </summary>
public sealed class DutyStore
{
    private readonly JsonDocumentStore<DutyFile> _store;

    /// <summary>Creates a store over a file.</summary>
    public DutyStore(string filePath, StoreHealth? health = null)
    {
        FilePath = filePath;
        _store = new JsonDocumentStore<DutyFile>(filePath, "the duties", StoreFailureMode.ReadOnly, health);
    }

    /// <summary>Where it is kept.</summary>
    public string FilePath { get; }


    /// <summary>What the file holds.</summary>
    public DutyFile Load() =>
        _store.Load() is { } file
            ? new DutyFile(file.Duties ?? [], file.Queue ?? [])
            : DutyFile.Empty;

    /// <summary>Replaces the file; whether it was saved.</summary>
    public bool Save(DutyFile file) => _store.Save(file);
}
