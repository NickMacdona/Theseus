using Theseus.Model.Primitives;

namespace Theseus.Model.Board;

/// <inheritdoc />
public sealed class TabColourAllocator : ITabColourAllocator
{
    /// <inheritdoc />
    public string Allocate(ColourAllocationState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (state.InUse.Count == 0)
        {
            return TabColourPalette.All[0];
        }

        List<OkLabColour> taken = state.InUse.Select(OkLabConverter.FromHex).ToList();

        List<string> free = TabColourPalette.All
            .Where(c => !state.InUse.Any(u => string.Equals(u, c, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (free.Count > 0)
        {
            return FarthestFrom(free, taken);
        }

        TabColourRelease? oldestFreed = state.RecentlyFreed
            .Where(r => TabColourPalette.Contains(r.ColourHex))
            .OrderBy(r => r.FreedUtc)
            .ThenBy(r => TabColourPalette.IndexOf(r.ColourHex))
            .FirstOrDefault();

        if (oldestFreed is not null)
        {
            return TabColourPalette.All[TabColourPalette.IndexOf(oldestFreed.ColourHex)];
        }

        return LeastUsed(state.InUse);
    }

    private static string FarthestFrom(IReadOnlyList<string> candidates, IReadOnlyList<OkLabColour> taken)
    {
        string best = candidates[0];
        double bestDistance = double.NegativeInfinity;

        foreach (string candidate in candidates)
        {
            OkLabColour colour = OkLabConverter.FromHex(candidate);
            double nearest = taken.Min(t => OkLabConverter.Distance(colour, t));

            if (nearest > bestDistance + Tolerance)
            {
                best = candidate;
                bestDistance = nearest;
            }
        }

        return best;
    }

    private static string LeastUsed(IReadOnlyList<string> inUse)
    {
        string best = TabColourPalette.All[0];
        int fewest = int.MaxValue;

        foreach (string colour in TabColourPalette.All)
        {
            int count = inUse.Count(u => string.Equals(u, colour, StringComparison.OrdinalIgnoreCase));

            if (count < fewest)
            {
                fewest = count;
                best = colour;
            }
        }

        return best;
    }

    private const double Tolerance = 1e-9;
}
