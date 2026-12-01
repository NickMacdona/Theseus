using System.Text.Json;
using Theseus.Core.Abstractions;
using Theseus.Core.Domain;

namespace Theseus.Core.Persistence;

/// <inheritdoc />
public sealed class BoardStore : IBoardStore
{
    private readonly GuardedFile _file;

    /// <summary>Creates a store over a <c>board.json</c> file. Unreadable, it opens empty and refuses every save.</summary>
    public BoardStore(string path, StoreHealth? health = null) =>
        _file = new GuardedFile(path, "the board's card placements", StoreFailureMode.ReadOnly, health);

    /// <summary>The store's file, with the owner's ways out when it cannot be read.</summary>
    public GuardedFile File => _file;

    /// <inheritdoc />
    public IReadOnlyList<WorkstreamSidecar> Read() =>
        _file.Open(text => JsonSerializer.Deserialize<List<WorkstreamSidecar>>(text, TheseusJson.Readable)) ?? [];

    /// <inheritdoc />
    public void Write(IReadOnlyList<WorkstreamSidecar> sidecars)
    {
        ArgumentNullException.ThrowIfNull(sidecars);
        _file.Write(JsonSerializer.Serialize(sidecars, TheseusJson.Readable));
    }
}
