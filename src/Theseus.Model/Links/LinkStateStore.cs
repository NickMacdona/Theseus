using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Model.Diagnostics;
using Theseus.Model.Persistence;

namespace Theseus.Model.Links;

/// <summary>
/// <c>links.json</c>: every link, removed ones included, rewritten whole on each change. A file that is there but cannot
/// be read opens with no links and is never saved over until the owner chooses what to do.
/// </summary>
public sealed class LinkStateStore
{
    private readonly JsonDocumentStore<List<Link>> _store;

    /// <summary>Creates a store over a file.</summary>
    public LinkStateStore(string filePath, StoreHealth? health = null)
    {
        FilePath = filePath;
        _store = new JsonDocumentStore<List<Link>>(filePath, "the links between cards", StoreFailureMode.ReadOnly, health,
            parse: Parse);
    }

    /// <summary>Where it is kept.</summary>
    public string FilePath { get; }


    /// <summary>Every link in the file.</summary>
    public IReadOnlyList<Link> Load() => _store.Load() ?? [];

    /// <summary>Replaces the file with these links; whether it was saved.</summary>
    public bool Save(IReadOnlyList<Link> links) => _store.Save([.. links]);

    private List<Link>? Parse(string text)
    {
        if (JsonNode.Parse(text) is not JsonArray links)
        {
            return null;
        }

        if (LegacyLinks.Upgrade(links) is var upgraded and > 0)
        {
            TheseusLog.Information("Read {Count} link(s) in {Path} saved as spawned or feeds as hand-overs and report-backs",
                upgraded, FilePath);
        }

        return links.Deserialize<List<Link>>(TheseusJson.Readable);
    }
}
