using Theseus.Model.Abstractions;
using Theseus.Model.Domain;

namespace Theseus.Model.Persistence;

/// <inheritdoc />
public sealed class BoardStore : IBoardRepository
{
    private readonly JsonDocumentStore<List<WorkstreamSidecar>> _store;

    /// <summary>Creates a store over a <c>board.json</c> file. Unreadable, it opens empty and refuses every save.</summary>
    public BoardStore(string path, StoreHealth? health = null) =>
        _store = new JsonDocumentStore<List<WorkstreamSidecar>>(path, "the board's card placements", StoreFailureMode.ReadOnly, health);

    /// <inheritdoc />
    public IReadOnlyList<WorkstreamSidecar> Read() => _store.Load() ?? [];

    /// <inheritdoc />
    public void Write(IReadOnlyList<WorkstreamSidecar> sidecars)
    {
        ArgumentNullException.ThrowIfNull(sidecars);
        _store.Save([.. sidecars]);
    }
}
