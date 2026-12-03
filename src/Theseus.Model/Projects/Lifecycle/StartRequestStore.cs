using Theseus.Model.Persistence;

namespace Theseus.Model.Projects;

/// <summary>
/// <c>start-requests.json</c>: every start request, decided ones included, rewritten whole on each change, so a request
/// survives a restart (sessions-run-the-project item 15). A file that cannot be read is logged and treated as empty.
/// </summary>
public sealed class StartRequestStore
{
    private readonly JsonDocumentStore<List<StartRequest>> _store;

    /// <summary>Creates a store over a file.</summary>
    public StartRequestStore(string filePath, StoreHealth? health = null)
    {
        FilePath = filePath;
        _store = new JsonDocumentStore<List<StartRequest>>(filePath, "the requests to start paused cards", StoreFailureMode.ReadOnly, health);
    }

    /// <summary>Where the requests are kept.</summary>
    public string FilePath { get; }

    /// <summary>Every request in the file.</summary>
    public IReadOnlyList<StartRequest> Load() =>
        _store.Load() ?? [];

    /// <summary>Replaces the file with these requests.</summary>
    public bool Save(IReadOnlyList<StartRequest> requests) =>
        _store.Save([.. requests]);
}
