namespace Theseus.Model.Method;

/// <summary>
/// A rules file of the method other than its README, such as its coding rules: the file's title is the group, each
/// <c>## </c> heading a rule, its <c>Why:</c> line the reason, and the rest of the section how it is kept.
/// </summary>
public sealed class WhyRules
{
    private const string Why = "Why:";

    /// <summary>The group a file holds.</summary>
    public RuleGroup Of(MethodFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        IReadOnlyList<MarkdownSection> sections = new MarkdownSections(2).Of(file.Text);
        MarkdownSection opening = sections[0];
        IReadOnlyList<MarkdownSection> titled = new MarkdownSections(1).Of(opening.Body);
        string title = titled.Count > 1 ? titled[1].Heading : TitleFrom(file.Name);
        string introduction = titled.Count > 1 ? titled[1].Body : opening.Body;

        List<MethodRule> rules = [.. sections.Skip(1).Select(section => Rule(section, file.Path))];

        return new RuleGroup(title, introduction.Trim(), rules, new MethodSource(file.Path));
    }

    private static MethodRule Rule(MarkdownSection section, string path)
    {
        string[] lines = section.Body.Split('\n');
        string? why = lines.FirstOrDefault(line => line.StartsWith(Why, StringComparison.Ordinal));
        string rest = string.Join('\n', lines.Where(line => !ReferenceEquals(line, why))).Trim();
        string reason = why is null ? rest : $"{why[Why.Length..].Trim()}\n\n{rest}".Trim();

        return new MethodRule(section.Heading, reason, null, new MethodSource(path, section.Line));
    }

    private static string TitleFrom(string name)
    {
        string words = Path.GetFileNameWithoutExtension(name).Replace('-', ' ');

        return words.Length == 0 ? name : char.ToUpperInvariant(words[0]) + words[1..];
    }
}
