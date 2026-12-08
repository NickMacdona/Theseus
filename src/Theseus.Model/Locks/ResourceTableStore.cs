using Theseus.Model.Persistence;

namespace Theseus.Model.Locks;

/// <summary>
/// <c>resources.json</c> in Theseus's data folder: the resource table, seeded on first use, with every ruling the
/// arbiter or the owner has made written into it.
/// </summary>
public sealed class ResourceTableStore
{
    private readonly JsonDocumentStore<List<ResourceRule>> _store;

    /// <summary>Creates a store over a file. Unreadable, the seeded table is used and nothing is saved over it.</summary>
    public ResourceTableStore(string filePath, StoreHealth? health = null)
    {
        FilePath = filePath;
        _store = new JsonDocumentStore<List<ResourceRule>>(filePath, "the lock resource table", StoreFailureMode.ReadOnly, health);
    }

    public string FilePath { get; }

    public ResourceTable Load()
    {
        List<ResourceRule>? rules = _store.Load();

        if (rules is not null)
        {
            return new ResourceTable(rules);
        }

        ResourceTable seeded = ResourceTable.Seeded();

        if (!_store.IsUnreadable)
        {
            Save(seeded);
        }

        return seeded;
    }

    public bool Save(ResourceTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        return _store.Save([.. table.Rules]);
    }
}
