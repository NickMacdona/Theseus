using System.Text;

namespace Theseus.Model.Method;

/// <summary>The Rules page, and a page for each group of rules: each rule with its reason and what it was learnt from.</summary>
public sealed class RulePages
{
    /// <summary>The pages, with the address of each rules file's page by its path.</summary>
    public (IReadOnlyList<MethodPage> Pages, IReadOnlyDictionary<string, string> FilePages) Of(MethodBook book)
    {
        ArgumentNullException.ThrowIfNull(book);

        List<MethodPage> pages = [];
        Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        StringBuilder list = new StringBuilder("# Rules\n\n")
            .Append("The rules every piece of work keeps, in ").Append(book.RuleGroups.Count)
            .Append(" groups. Each rule says why it holds, and how it is kept.\n\n");

        for (int index = 0; index < book.RuleGroups.Count; index++)
        {
            RuleGroup group = book.RuleGroups[index];
            string id = $"rules/{index + 1}";
            list.Append("- [").Append(group.Title).Append("](").Append(MethodPage.Scheme).Append(':').Append(id).Append("): ")
                .Append(group.Rules.Count).Append(group.Rules.Count == 1 ? " rule" : " rules").Append('\n');
            pages.Add(new MethodPage(id, group.Title, 1, Group(group), group.Source));
            files.TryAdd(group.Source.Path, id);
        }

        foreach (MethodProblem problem in book.Problems.Where(problem => new MethodPaths().IsRulesFile(new MethodFile(problem.Path, string.Empty))))
        {
            list.Append("\n").Append(problem.Path).Append(": ").Append(problem.Text).Append('\n');
        }

        pages.Insert(0, new MethodPage("rules", "Rules", 0, list.ToString(), book.Readme is null ? null : new MethodSource(book.Readme.Path)));

        return (pages, files);
    }

    private static string Group(RuleGroup group)
    {
        StringBuilder page = new StringBuilder("# ").Append(group.Title).Append("\n\n");

        if (group.Introduction.Length > 0)
        {
            page.Append(group.Introduction).Append("\n\n");
        }

        foreach (MethodRule rule in group.Rules)
        {
            if (rule.Preamble is { } preamble)
            {
                page.Append(preamble).Append("\n\n");
            }

            page.Append("### ").Append(rule.Rule).Append("\n\n");

            if (rule.Reason.Length > 0)
            {
                page.Append(rule.Reason).Append("\n\n");
            }

            if (rule.LearntFrom is { } learnt)
            {
                page.Append("*Learnt from: ").Append(learnt).Append("*\n\n");
            }
        }

        return page.ToString();
    }
}
