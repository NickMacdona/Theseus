using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Diagnostics;
using Theseus.Core.Persistence;

namespace Theseus.Core.Links;

/// <summary>
/// <c>links.json</c>: every link, removed ones included, rewritten whole on each change. A file that is there but cannot
/// be read opens with no links and is never saved over until the owner chooses what to do (Nigel, 2026-12-01).
/// </summary>
public sealed class LinkStateStore
{
    private readonly GuardedFile _file;

    /// <summary>Creates a store over a file.</summary>
    public LinkStateStore(string filePath, StoreHealth? health = null)
    {
        FilePath = filePath;
        _file = new GuardedFile(filePath, "the links between cards", StoreFailureMode.ReadOnly, health);
    }

    /// <summary>Where it is kept.</summary>
    public string FilePath { get; }

    /// <summary>The store's file, with the owner's ways out when it cannot be read.</summary>
    public GuardedFile File => _file;

    /// <summary>Every link in the file.</summary>
    public IReadOnlyList<Link> Load() => _file.Open(Parse) ?? [];

    /// <summary>Replaces the file with these links; whether it was saved.</summary>
    public bool Save(IReadOnlyList<Link> links) => _file.Write(JsonSerializer.Serialize(links, TheseusJson.Readable));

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
