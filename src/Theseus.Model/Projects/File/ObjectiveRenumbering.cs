using System.Text.RegularExpressions;

namespace Theseus.Model.Projects;

/// <summary>
/// Moves every objective of a phase after a given one down by one, to make room for an objective inserted there: each
/// moved heading, and each reference to a moved number in the lines Theseus writes (criteria's Waiting and Evidence notes,
/// Round lines and the Rounds table). Prose is the owner's and is left as written.
/// </summary>
public sealed partial class ObjectiveRenumbering
{
    private readonly ProjectFile _file;

    /// <summary>Plans the move for the objectives of <paramref name="phase"/> numbered after <paramref name="afterMinor"/>.</summary>
    public ObjectiveRenumbering(ProjectFile file, int phase, int afterMinor)
    {
        ArgumentNullException.ThrowIfNull(file);

        _file = file;
        Moves = file.Phases.Where(each => each.Number == phase)
            .SelectMany(each => each.Objectives)
            .Select(objective => (objective.Number, Minor: Minor(objective.Number)))
            .Where(objective => objective.Minor > afterMinor)
            .OrderBy(objective => objective.Minor)
            .ToDictionary(objective => objective.Number, objective => $"{phase}.{objective.Minor + 1}", StringComparer.Ordinal);
    }

    /// <summary>Each moved objective's number and the number it takes, in file order.</summary>
    public IReadOnlyDictionary<string, string> Moves { get; }

    /// <summary>"4.2 to 4.3, 4.3 to 4.4", or empty when nothing moves.</summary>
    public string Described => string.Join(", ", Moves.Select(move => $"{move.Key} to {move.Value}"));

    /// <summary>The text with every move made; each line keeps its own ending.</summary>
    public string Apply(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (Moves.Count == 0)
        {
            return text;
        }

        string[] lines = text.Split('\n');
        HashSet<int> written = WrittenLines(lines);

        foreach (ProjectObjective objective in _file.Objectives.Where(each => Moves.ContainsKey(each.Number)))
        {
            int index = objective.Line - 1;
            string old = $"### Objective {objective.Number}:";
            lines[index] = $"### Objective {Moves[objective.Number]}:{lines[index][old.Length..]}";
            written.Remove(index);
        }

        foreach (int index in written)
        {
            lines[index] = Reference().Replace(lines[index], match => Moves.GetValueOrDefault(match.Value) ?? match.Value);
        }

        return string.Join('\n', lines);
    }

    private HashSet<int> WrittenLines(string[] lines)
    {
        HashSet<int> written = [.. _file.RoundsTable.Select(round => round.Line - 1)];

        for (int index = 0; index < lines.Length; index++)
        {
            string trimmed = lines[index].Trim();

            if (trimmed.StartsWith(CriterionWaiting.Label, StringComparison.Ordinal)
                || trimmed.StartsWith(ProjectCriterion.EvidenceLabel, StringComparison.Ordinal)
                || trimmed.StartsWith("**Round:**", StringComparison.Ordinal))
            {
                written.Add(index);
            }
        }

        return written;
    }

    private static int Minor(string number) =>
        int.Parse(number[(number.IndexOf('.', StringComparison.Ordinal) + 1)..], System.Globalization.CultureInfo.InvariantCulture);

    [GeneratedRegex(@"(?<![\d.])\d+\.\d+(?!\d|\.\d)")]
    private static partial Regex Reference();
}
