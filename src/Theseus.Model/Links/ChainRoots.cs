namespace Theseus.Model.Links;

/// <summary>
/// Which chain each linked card belongs to, named by the card the chain starts from: the one at the
/// top of its hand-overs. A card with no hand-over link is in no chain and is left out.
/// </summary>
public static class ChainRoots
{
    /// <summary>Every card in a chain, mapped to the key of the card its chain starts from.</summary>
    public static IReadOnlyDictionary<string, string> Of(IEnumerable<Link> links)
    {
        ArgumentNullException.ThrowIfNull(links);

        List<Link> handOvers = links.Where(link => link.IsActive && link.Kind == LinkKind.HandsOver).ToList();
        Dictionary<string, string> parentOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (Link? link in handOvers)
        {
            parentOf.TryAdd(link.To, link.From);
        }

        Dictionary<string, string> roots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (string? key in handOvers.SelectMany(link => new[] { link.From, link.To }))
        {
            if (roots.ContainsKey(key))
            {
                continue;
            }

            string root = key;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };

            while (parentOf.TryGetValue(root, out string? parent) && seen.Add(parent))
            {
                root = parent;
            }

            roots[key] = root;
        }

        return roots;
    }
}
