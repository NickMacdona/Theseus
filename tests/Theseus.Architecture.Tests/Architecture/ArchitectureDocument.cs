using System.Text.RegularExpressions;

namespace Theseus.Tests.Architecture;

/// <summary>
/// The parts of <c>docs/architecture.md</c> the placement tests enforce, read between their markers, so the document is
/// the one place the features, their order, the structural folders and the allowed references are written down.
/// </summary>
public sealed partial class ArchitectureDocument
{
    private static readonly string[] ProjectNames = ["Model", "ViewModels", "Infrastructure", "Server", "App", "Contracts", "Hook", "Launcher"];

    /// <summary>Reads the document under the repository.</summary>
    public ArchitectureDocument(SourceTree source)
        : this(File.ReadAllText(Path.Combine(source.Root, "docs", "architecture.md")))
    {
    }

    /// <summary>Reads the document's text.</summary>
    public ArchitectureDocument(string text)
    {
        Features = [.. Lines(Section(text, "features")).Where(line => line.StartsWith("- ", StringComparison.Ordinal)).Select(line => line[2..].Trim())];

        Dictionary<string, int> levels = new(StringComparer.Ordinal);
        int level = 0;

        foreach (string line in Lines(Section(text, "feature order")).Where(line => !line.StartsWith("```", StringComparison.Ordinal)))
        {
            foreach (string feature in line.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                levels[feature] = level;
            }

            level++;
        }

        Levels = levels;

        Dictionary<string, IReadOnlySet<string>> structural = new(StringComparer.Ordinal);

        foreach (string[] cells in Rows(Section(text, "structural folders")))
        {
            structural[cells[0]] = cells[1].StartsWith('(')
                ? new HashSet<string>(StringComparer.Ordinal)
                : new HashSet<string>(cells[1].Split(',', StringSplitOptions.TrimEntries), StringComparer.Ordinal);
        }

        StructuralFolders = structural;

        Dictionary<string, IReadOnlySet<string>> references = new(StringComparer.Ordinal);

        foreach (string[] cells in Rows(Section(text, "references")))
        {
            HashSet<string> allowed = [.. ProjectNames.Where(name => Regex.IsMatch(cells[1], $@"\b{name}\b"))];

            foreach (string project in cells[0].Split(',', StringSplitOptions.TrimEntries))
            {
                references[project] = allowed;
            }
        }

        AllowedReferences = references;
    }

    /// <summary>The closed list of features, in the order written.</summary>
    public IReadOnlyList<string> Features { get; }

    /// <summary>Each feature's level in the dependency order: a feature may depend only on lower levels.</summary>
    public IReadOnlyDictionary<string, int> Levels { get; }

    /// <summary>Each project's folders that belong to no feature, by short project name.</summary>
    public IReadOnlyDictionary<string, IReadOnlySet<string>> StructuralFolders { get; }

    /// <summary>The projects each project may reference, by short project name.</summary>
    public IReadOnlyDictionary<string, IReadOnlySet<string>> AllowedReferences { get; }

    private static string Section(string text, string name)
    {
        Match match = Regex.Match(text, $@"<!-- {Regex.Escape(name)}:[^>]*-->(?<body>.*?)<!-- /{Regex.Escape(name)} -->", RegexOptions.Singleline);

        return match.Success ? match.Groups["body"].Value : throw new FormatException($"docs/architecture.md has no '{name}' section");
    }

    private static IEnumerable<string> Lines(string section) =>
        section.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0);

    private static IEnumerable<string[]> Rows(string section) =>
        Lines(section)
            .Where(line => line.StartsWith('|') && !TableRule().IsMatch(line))
            .Skip(1)
            .Select(line => line.Trim('|').Split('|', StringSplitOptions.TrimEntries));

    [GeneratedRegex(@"^\|[\s|:-]+\|$")]
    private static partial Regex TableRule();
}
