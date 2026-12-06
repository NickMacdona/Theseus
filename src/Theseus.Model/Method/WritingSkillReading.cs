using System.Text.RegularExpressions;

namespace Theseus.Model.Method;

/// <summary>Reads a skill file: its front matter, and the line that says which stages it serves.</summary>
public sealed partial class WritingSkillReading
{
    /// <summary>The skill a <c>SKILL.md</c> holds.</summary>
    /// <exception cref="MethodFormatException">It has no front matter, or no name in it.</exception>
    public WritingSkill Read(MethodFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        string[] lines = file.Text.ReplaceLineEndings("\n").Split('\n');

        if (lines.Length == 0 || lines[0].Trim() != "---")
        {
            throw new MethodFormatException(1, "it does not start with front matter between '---' lines");
        }

        int end = Array.FindIndex(lines, 1, line => line.Trim() == "---");

        if (end < 0)
        {
            throw new MethodFormatException(1, "its front matter has no closing '---'");
        }

        string? name = Field(lines[1..end], "name");
        string description = Field(lines[1..end], "description") ?? string.Empty;
        string stagesLine = lines.Skip(end + 1).FirstOrDefault(line => StagesLine().IsMatch(line))?.Trim() ?? string.Empty;
        List<string> stages = [.. Code().Matches(stagesLine).Select(match => match.Groups[1].Value)];

        return new WritingSkill(name ?? throw new MethodFormatException(2, "its front matter has no 'name:'"), description,
            stagesLine, stages, new MethodSource(file.Path));
    }

    private static string? Field(string[] lines, string name) => lines
        .Where(line => line.StartsWith(name + ":", StringComparison.Ordinal))
        .Select(line => line[(name.Length + 1)..].Trim())
        .FirstOrDefault();

    [GeneratedRegex(@"^\*\*Pipelines?:\*\*")]
    private static partial Regex StagesLine();

    [GeneratedRegex(@"`([a-z][a-z-]*)`")]
    private static partial Regex Code();
}
