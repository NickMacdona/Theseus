using System.Text;

namespace Theseus.Model.Method;

/// <summary>Every page of the Method screen, in the order of its list of parts, built from one reading of the method.</summary>
public sealed class MethodPages
{
    private readonly TheseusEnforcement _enforcement = new();
    private readonly MethodPaths _paths = new();
    private readonly MethodDiagrams _diagrams;

    /// <summary>Builds pages with the checks Theseus runs.</summary>
    public MethodPages()
    {
        _diagrams = new MethodDiagrams(_enforcement);
    }

    /// <summary>The pages, the overview first.</summary>
    public IReadOnlyList<MethodPage> Of(MethodBook book)
    {
        ArgumentNullException.ThrowIfNull(book);

        ReferencePages reference = new ReferencePages();
        (IReadOnlyList<MethodPage> rules, IReadOnlyDictionary<string, string> ruleFiles) = new RulePages().Of(book);
        List<MethodPage> pipelines = [.. new PipelinePages(_enforcement, _diagrams).Of(book)];

        List<MethodPage> pages =
        [
            Overview(book),
            What(book),
            .. rules,
            .. pipelines,
            reference.ProjectFormat(book),
            reference.Skills(book),
            reference.Templates(book),
            reference.Hooks(book),
            reference.Enforced(book, _enforcement),
        ];

        MethodLinks links = new MethodLinks(FilePages(book, ruleFiles), [.. book.Files.Select(file => file.Path)]);

        return [.. pages.Select(page => page.Source is { } source ? page with { Markdown = links.Rewrite(page.Markdown, source.Path) } : page)];
    }

    private MethodPage Overview(MethodBook book)
    {
        int rules = book.RuleGroups.Sum(group => group.Rules.Count);
        StringBuilder page = new StringBuilder("# How it hangs together\n\n")
            .Append("The method kit").Append(book.Version is null ? string.Empty : ", " + book.Version)
            .Append(", says how a piece of work is run. It has ").Append(book.RuleGroups.Count).Append(" groups of rules that hold everywhere, ")
            .Append("a project format, and ").Append(book.Pipelines.Count)
            .Append(" pipelines: the stages a piece of work goes through, and the gate after each, which says what must be true before it moves on. ")
            .Append("Writing skills tell a session what to do at each stage, and hooks put the rules into every session. ")
            .Append("A part Theseus checks for itself says \"Theseus enforces\".\n\n")
            .Append("```mermaid\n").Append(_diagrams.Overview(book)).Append("\n```\n\n")
            .Append("In the diagram a box is a part of the method and a six-sided box is a gate. A dotted line means one part is used by another.\n\n")
            .Append("## The parts\n\n")
            .Append($"- [What the method is]({MethodPage.Scheme}:what): what it is for, and its two modes\n")
            .Append($"- [Rules]({MethodPage.Scheme}:rules): {book.RuleGroups.Count} groups, {rules} rules, each with its reason\n")
            .Append($"- [Pipelines]({MethodPage.Scheme}:pipelines): {string.Join(", ", book.Pipelines.Select(pipeline => pipeline.Name))}, each as a diagram\n")
            .Append($"- [Project format]({MethodPage.Scheme}:project-format): objectives, criteria, the owner's gates and rounds\n")
            .Append($"- [Writing skills]({MethodPage.Scheme}:skills): {book.Skills.Count} skills\n")
            .Append($"- [Templates]({MethodPage.Scheme}:templates): what a new project begins with\n")
            .Append($"- [Hooks and guards]({MethodPage.Scheme}:hooks): what runs at the start of a session and before each tool call\n")
            .Append($"- [What Theseus enforces]({MethodPage.Scheme}:enforced): what Theseus checks for itself\n");

        if (book.Problems.Count > 0)
        {
            page.Append("\n## Files that could not be read\n\n");

            foreach (MethodProblem problem in book.Problems)
            {
                page.Append("- `").Append(problem.Path).Append("`: ").Append(problem.Text).Append('\n');
            }
        }

        return new MethodPage("overview", "How it hangs together", 0, page.ToString(), book.Readme is null ? null : new MethodSource(book.Readme.Path));
    }

    private MethodPage What(MethodBook book)
    {
        if (book.Readme is not { } readme)
        {
            return new MethodPage("what", "What the method is", 0, $"# What the method is\n\nThe method folder has no {_paths.Readme}.\n", null);
        }

        IEnumerable<string> kept = new MarkdownSections(2).Of(readme.Text)
            .Where(section => !ReadmeRules.Sections.Contains(section.Heading))
            .Select(section => section.Heading.Length == 0 ? section.Body : $"## {section.Heading}\n\n{section.Body}");

        return new MethodPage("what", "What the method is", 0, string.Join("\n\n", kept), new MethodSource(readme.Path));
    }

    private IReadOnlyDictionary<string, string> FilePages(MethodBook book, IReadOnlyDictionary<string, string> ruleFiles)
    {
        Dictionary<string, string> pages = new Dictionary<string, string>(ruleFiles, StringComparer.OrdinalIgnoreCase)
        {
            [_paths.Readme] = "what",
            [_paths.ProjectFormat] = "project-format",
            [_paths.Hooks] = "hooks",
        };

        foreach (MethodPipeline pipeline in book.Pipelines)
        {
            pages[pipeline.Source.Path] = "pipeline/" + pipeline.Name;
        }

        foreach (MethodFile file in book.FilesUnder(_paths.Starter))
        {
            pages[file.Path] = "templates";
        }

        foreach (WritingSkill skill in book.Skills)
        {
            pages[skill.Source.Path] = "skills";
        }

        return pages;
    }
}
