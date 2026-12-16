using System.Text.Json.Nodes;

namespace Theseus.Core.Mcp;

/// <summary>A feature's own facts about the calling card, added to what <c>whoami</c> answers. Facts and paths only.</summary>
public interface IWhoAmIFacts
{
    /// <summary>Adds properties to <paramref name="facts"/> for the calling session's card, or nothing when it has none to add.</summary>
    Task AddAsync(McpSession session, JsonObject facts, CancellationToken cancellationToken);
}

/// <summary>
/// Every source <c>whoami</c> asks, in the order added. A registry service: a module listed after
/// Board adds its source at startup with <c>registry.Service&lt;WhoAmIFacts&gt;().Add(...)</c>.
/// </summary>
public sealed class WhoAmIFacts
{
    private volatile IReadOnlyList<IWhoAmIFacts> _sources = [];

    public IReadOnlyList<IWhoAmIFacts> Sources => _sources;

    public void Add(IWhoAmIFacts source)
    {
        ArgumentNullException.ThrowIfNull(source);

        _sources = [.. _sources, source];
    }
}
