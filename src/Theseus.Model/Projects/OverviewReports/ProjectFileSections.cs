namespace Theseus.Model.Projects;

/// <summary>
/// The parts of a project file an overview quotes word for word: the prose under its title, and its second-level
/// sections, such as Objective, Acceptance criteria, Repos, Decisions and Related projects.
/// </summary>
public sealed class ProjectFileSections
{
    private readonly Dictionary<string, IReadOnlyList<string>> _sections = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads a project file's text.</summary>
    public ProjectFileSections(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        List<string> intro = [];
        List<string>? current = null;

        foreach (string line in lines)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                current = [];
                _sections[line[3..].Trim()] = current;
            }
            else if (current is not null)
            {
                current.Add(line);
            }
            else if (!line.StartsWith("# ", StringComparison.Ordinal) && !IsLabel(line))
            {
                intro.Add(line);
            }
        }

        Intro = Trimmed(intro);
    }

    /// <summary>The prose between the title and the first section, without the labelled lines such as Kit.</summary>
    public string Intro { get; }

    /// <summary>A section's text, trimmed of blank lines at either end; empty when the file has no such section.</summary>
    public string Section(string heading) => _sections.TryGetValue(heading, out IReadOnlyList<string>? lines) ? Trimmed(lines) : string.Empty;

    /// <summary>A section's table rows below its header, each as its cells; none when it has no table.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows(string heading)
    {
        if (!_sections.TryGetValue(heading, out IReadOnlyList<string>? lines))
        {
            return [];
        }

        List<string> table = [.. lines.Select(line => line.Trim()).SkipWhile(line => !line.StartsWith('|')).TakeWhile(line => line.StartsWith('|'))];

        return [.. table.Skip(2).Select(Cells)];
    }

    /// <summary>The records a session's prose rests on, as they stand now in this file.</summary>
    public OverviewSnapshot SnapshotOf(ProjectFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        PlanDiagram plan = new(file);

        return new OverviewSnapshot(
            file.Objectives.ToDictionary(objective => objective.Number, plan.StateOf, StringComparer.Ordinal),
            [.. Rows("Decisions").Select(cells => string.Join(" | ", cells))],
            [.. Rows("Repos").Select(cells => string.Join(" | ", cells))]);
    }

    private static IReadOnlyList<string> Cells(string row)
    {
        string inner = row.Trim();
        inner = inner.StartsWith('|') ? inner[1..] : inner;
        inner = inner.EndsWith('|') ? inner[..^1] : inner;

        return [.. inner.Split('|').Select(cell => cell.Trim())];
    }

    private static bool IsLabel(string line) => line.StartsWith("**", StringComparison.Ordinal) && line.Contains(":**", StringComparison.Ordinal);

    private static string Trimmed(IReadOnlyList<string> lines) =>
        string.Join('\n', lines.SkipWhile(string.IsNullOrWhiteSpace).Reverse().SkipWhile(string.IsNullOrWhiteSpace).Reverse());
}
