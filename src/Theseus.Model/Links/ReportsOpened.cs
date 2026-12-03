using System.Text.Json;
using Theseus.Model.Persistence;

namespace Theseus.Model.Links;

/// <summary>
/// Which later reports the owner has opened, by link: the time of the report he opened on each. A box's "Reported again
/// after you confirmed" line shows until he opens that report, and again only for a report filed after it.
/// </summary>
public sealed class ReportsOpened
{
    private readonly JsonDocumentStore<Dictionary<string, DateTimeOffset>> _store;
    private Dictionary<string, DateTimeOffset>? _opened;

    /// <summary>Creates the record over its file, read when first asked.</summary>
    public ReportsOpened(string path, StoreHealth? health = null) =>
        _store = new JsonDocumentStore<Dictionary<string, DateTimeOffset>>(path, "the reports you have opened", StoreFailureMode.ReadOnly, health, options: JsonSerializerOptions.Default);

    /// <summary>Whether the owner has opened this report, or one filed after it, on this link.</summary>
    public bool HasOpened(string linkId, DateTimeOffset reportAtUtc) =>
        Opened().TryGetValue(linkId, out DateTimeOffset at) && at >= reportAtUtc;

    /// <summary>Records that the owner opened the report filed at this time on this link.</summary>
    public void Open(string linkId, DateTimeOffset reportAtUtc)
    {
        Dictionary<string, DateTimeOffset> opened = Opened();

        if (opened.TryGetValue(linkId, out DateTimeOffset at) && at >= reportAtUtc)
        {
            return;
        }

        opened[linkId] = reportAtUtc;
        _store.Save(opened);
    }

    private Dictionary<string, DateTimeOffset> Opened() =>
        _opened ??= new Dictionary<string, DateTimeOffset>(
            _store.Load() ?? [],
            StringComparer.OrdinalIgnoreCase);
}
