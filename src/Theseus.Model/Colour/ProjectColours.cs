namespace Theseus.Model.Colour;

/// <summary>
/// Each project's own colour: taken from <see cref="ProjectColourPalette"/>, which no
/// workstream colour is in, so a project never shares a card's colour; two projects avoid each other's while the palette
/// has room. A colour once given is kept by project name, unless it is not a project colour, when it is given again.
/// </summary>
public static class ProjectColours
{
    /// <summary>
    /// The saved colours with a project colour for every project that has none, or has one from outside the palette. Where
    /// projects on the board share a colour and the palette still has one nobody holds, all but the first in name order
    /// take an unused one, so colours tell projects apart wherever they are shown.
    /// Colours are given in name order, so the result does not depend on the order the projects were read in. The same
    /// dictionary comes back when nothing changed.
    /// </summary>
    /// <param name="saved">The colours kept so far, by project name.</param>
    /// <param name="projects">The names of the projects on the board.</param>
    public static IReadOnlyDictionary<string, string> Assign(IReadOnlyDictionary<string, string> saved, IEnumerable<string> projects)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(projects);

        List<string> names = projects.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        List<string> missing = names.Where(name => Of(saved, name) is null).ToList();
        List<string> sharing = names.Where(name => Of(saved, name) is not null)
            .GroupBy(name => Of(saved, name)!, StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => group.Skip(1))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        Dictionary<string, string> colours = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach ((string? name, string? colour) in saved)
        {
            if (ProjectColourPalette.Contains(colour))
            {
                colours[name] = colour;
            }
        }

        bool spread = false;

        foreach (string? name in sharing)
        {
            if (ProjectColourPalette.All.FirstOrDefault(colour => !colours.Values.Contains(colour, StringComparer.OrdinalIgnoreCase)) is not { } unused)
            {
                break;
            }

            colours[name] = unused;
            spread = true;
        }

        if (missing.Count == 0 && !spread)
        {
            return saved;
        }

        foreach (string? name in missing)
        {
            colours[name] = LeastUsed(colours.Values);
        }

        return colours;
    }

    /// <summary>A project's saved colour, matched by name ignoring case, or null when it has none from the project palette.</summary>
    public static string? Of(IReadOnlyDictionary<string, string> saved, string name)
    {
        ArgumentNullException.ThrowIfNull(saved);

        return saved.FirstOrDefault(entry => string.Equals(entry.Key, name, StringComparison.OrdinalIgnoreCase)).Value is { } colour
               && ProjectColourPalette.Contains(colour)
            ? colour
            : null;
    }

    // The first palette colour fewest projects hold: an unused one while there is one.
    private static string LeastUsed(IEnumerable<string> taken)
    {
        Dictionary<string, int> counts = taken.GroupBy(colour => colour, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);

        return ProjectColourPalette.All.MinBy(colour => counts.GetValueOrDefault(colour))!;
    }
}
