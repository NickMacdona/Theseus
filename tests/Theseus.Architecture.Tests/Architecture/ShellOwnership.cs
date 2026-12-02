using System.Text.RegularExpressions;

namespace Theseus.Tests.Architecture;

/// <summary>
/// The ownership tables of <c>docs/shell-shared-fields.md</c>: which feature each shell partial belongs to, and which
/// features each branch may change.
/// </summary>
public sealed partial class ShellOwnership
{
    /// <summary>The feature of <c>ShellViewModel.cs</c>, which holds the constructor and the shared fields.</summary>
    public const string Shared = "Shell";

    /// <summary>Reads the tables from the page's text.</summary>
    public ShellOwnership(string text)
    {
        Partials = Rows(Section(text, "partials")).ToDictionary(cells => cells[0], cells => cells[1], StringComparer.Ordinal);
        Branches = Rows(Section(text, "branches")).ToDictionary(
            cells => cells[0],
            cells => (IReadOnlySet<string>)new HashSet<string>(cells[1].Split(',', StringSplitOptions.TrimEntries), StringComparer.Ordinal),
            StringComparer.Ordinal);
    }

    /// <summary>Each partial's file name, and the feature it belongs to.</summary>
    public IReadOnlyDictionary<string, string> Partials { get; }

    /// <summary>Each branch listed, and the features it may change.</summary>
    public IReadOnlyDictionary<string, IReadOnlySet<string>> Branches { get; }

    /// <summary>
    /// What <paramref name="branch"/> changed that it may not: a partial of a feature it does not own, a partial not in
    /// the table, or a line added to the shared file without owning it. A branch not listed owns nothing.
    /// </summary>
    public IReadOnlyList<string> Breaches(string branch, IEnumerable<ShellFileChange> changes)
    {
        IReadOnlySet<string> owned = Branches.TryGetValue(branch, out IReadOnlySet<string>? features)
            ? features
            : new HashSet<string>(StringComparer.Ordinal);
        List<string> breaches = [];

        foreach (ShellFileChange change in changes)
        {
            if (!Partials.TryGetValue(change.File, out string? feature))
            {
                breaches.Add($"{change.File} is not in the partials table");
            }
            else if (owned.Contains(feature))
            {
                continue;
            }
            else if (feature == Shared)
            {
                if (change.Added > 0)
                {
                    breaches.Add($"{change.File}: {branch} may only delete its own fields here, and added {change.Added} lines");
                }
            }
            else
            {
                breaches.Add($"{change.File} belongs to {feature}, which {branch} does not own");
            }
        }

        return breaches;
    }

    private static string Section(string text, string name)
    {
        Match match = Regex.Match(text, $@"<!-- {Regex.Escape(name)}:[^>]*-->(?<body>.*?)<!-- /{Regex.Escape(name)} -->", RegexOptions.Singleline);

        return match.Success ? match.Groups["body"].Value : throw new FormatException($"docs/shell-shared-fields.md has no '{name}' section");
    }

    private static IEnumerable<string[]> Rows(string section) =>
        section.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith('|') && !TableRule().IsMatch(line))
            .Skip(1)
            .Select(line => line.Trim('|').Split('|').Select(cell => cell.Trim()).ToArray());

    [GeneratedRegex(@"^\|[\s|:-]+\|$")]
    private static partial Regex TableRule();
}
