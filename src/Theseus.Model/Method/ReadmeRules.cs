using System.Text.RegularExpressions;

namespace Theseus.Model.Method;

/// <summary>
/// The rule groups of the method's README: the sections the session rules are made from, each list item a rule whose
/// bold opening is the rule and whose rest is its reason.
/// </summary>
public sealed partial class ReadmeRules
{
    /// <summary>The README's sections that hold rules, in the order they are shown.</summary>
    public static IReadOnlyList<string> Sections { get; } =
    [
        "Rules that hold everywhere",
        "Branches, worktrees and merging",
        "Working unattended: decide, record, or park",
    ];

    private readonly RuleCitation _citation = new();

    /// <summary>The groups the README holds; a section it lacks is left out.</summary>
    public IReadOnlyList<RuleGroup> Of(MethodFile readme)
    {
        ArgumentNullException.ThrowIfNull(readme);

        IReadOnlyList<MarkdownSection> sections = new MarkdownSections(2).Of(readme.Text);
        List<RuleGroup> groups = [];

        foreach (string name in Sections)
        {
            if (sections.FirstOrDefault(section => section.Heading == name) is { } section)
            {
                groups.Add(Group(section, readme.Path));
            }
        }

        return groups;
    }

    private RuleGroup Group(MarkdownSection section, string path)
    {
        string[] lines = section.Body.Split('\n');
        List<string> introduction = [];
        List<MethodRule> rules = [];
        List<string> between = [];
        List<string>? item = null;
        int itemLine = 0;

        for (int index = 0; index <= lines.Length; index++)
        {
            string? line = index < lines.Length ? lines[index] : null;
            bool starts = line is not null && ItemStart().IsMatch(line);
            bool continues = line is not null && item is not null && (line.Length == 0 || char.IsWhiteSpace(line[0])) && !starts;

            if (continues)
            {
                item!.Add(line!);
                continue;
            }

            if (item is not null)
            {
                rules.Add(Rule(item, path, itemLine, between));
                between = [];
                item = null;
            }

            if (line is null)
            {
                break;
            }

            if (starts)
            {
                item = [ItemStart().Replace(line, string.Empty)];
                itemLine = section.BodyLine + index;
            }
            else if (rules.Count == 0)
            {
                introduction.Add(line);
            }
            else if (line.Trim().Length > 0)
            {
                between.Add(line.Trim());
            }
        }

        return new RuleGroup(section.Heading, string.Join('\n', introduction).Trim(), rules, new MethodSource(path, section.Line));
    }

    private MethodRule Rule(List<string> item, string path, int line, List<string> between)
    {
        string text = string.Join('\n', item.Select(each => Outdented(each))).Trim();
        (string withoutCitation, string? citation) = _citation.Split(text);
        Match lead = BoldLead().Match(withoutCitation);
        string rule = lead.Success ? lead.Groups[1].Value.Trim() : FirstSentence(withoutCitation);
        string reason = (lead.Success ? withoutCitation[lead.Length..] : withoutCitation[rule.Length..]).Trim();

        return new MethodRule(rule, reason, citation, new MethodSource(path, line))
        {
            Preamble = between.Count == 0 ? null : string.Join(' ', between),
        };
    }

    private static string Outdented(string line)
    {
        int spaces = line.Length - line.TrimStart(' ').Length;

        return line[Math.Min(spaces, 3)..];
    }

    private static string FirstSentence(string text)
    {
        int stop = text.IndexOf(". ", StringComparison.Ordinal);

        return stop < 0 ? text : text[..(stop + 1)];
    }

    [GeneratedRegex(@"^(?:-|\d+\.)\s+")]
    private static partial Regex ItemStart();

    [GeneratedRegex(@"^\*\*(.+?)\*\*")]
    private static partial Regex BoldLead();
}
