using System.Text;
using Theseus.Model.Guards;

namespace Theseus.Model.Method;

/// <summary>The pages that show a part of the method much as its files hold it: project format, skills, templates, hooks.</summary>
public sealed class ReferencePages
{
    private readonly MethodPaths _paths = new();

    /// <summary>The project format page, from its file.</summary>
    public MethodPage ProjectFormat(MethodBook book)
    {
        ArgumentNullException.ThrowIfNull(book);

        MethodFile? file = book.File(_paths.ProjectFormat);

        return new MethodPage("project-format", "Project format", 0,
            file?.Text ?? $"# Project format\n\nThe method folder has no {_paths.ProjectFormat}.\n", new MethodSource(_paths.ProjectFormat));
    }

    /// <summary>Each writing skill, its description and the stages it serves.</summary>
    public MethodPage Skills(MethodBook book)
    {
        ArgumentNullException.ThrowIfNull(book);

        StringBuilder page = new StringBuilder("# Writing skills\n\n")
            .Append("A writing skill tells a session what to do at a stage, and what to write. Each is a folder in ")
            .Append(_paths.Skills).Append(" with its SKILL.md.\n\n");

        foreach (WritingSkill skill in book.Skills)
        {
            page.Append("## ").Append(skill.Name).Append("\n\n").Append(skill.Description).Append("\n\n");

            if (skill.StagesLine.Length > 0)
            {
                page.Append(skill.StagesLine).Append("\n\n");
            }

            page.Append("File: `").Append(skill.Source.Path).Append("`\n\n");
        }

        Problems(page, book, _paths.Skills);

        return new MethodPage("skills", "Writing skills", 0, page.ToString(), new MethodSource(_paths.Skills));
    }

    /// <summary>The files a new project begins with, as they are written.</summary>
    public MethodPage Templates(MethodBook book)
    {
        ArgumentNullException.ThrowIfNull(book);

        StringBuilder page = new StringBuilder("# Templates\n\n")
            .Append("A new project begins from these files, in ").Append(_paths.Starter).Append(". Words in angle brackets are filled in.\n\n");

        foreach (MethodFile file in book.FilesUnder(_paths.Starter))
        {
            page.Append("## ").Append(file.Path).Append("\n\n```markdown\n").Append(file.Text.ReplaceLineEndings("\n").TrimEnd()).Append("\n```\n\n");
        }

        return new MethodPage("templates", "Templates", 0, page.ToString(), new MethodSource(_paths.Starter));
    }

    /// <summary>What the hooks run and when, and the guards Theseus installs.</summary>
    public MethodPage Hooks(MethodBook book)
    {
        ArgumentNullException.ThrowIfNull(book);

        StringBuilder page = new StringBuilder("# Hooks and guards\n\n");

        if (book.HooksDescription.Length > 0)
        {
            page.Append(book.HooksDescription).Append(".\n\n");
        }

        HashSet<string> guardFiles = [.. GuardCatalog.All.Select(guard => guard.Guard.FileName)];

        foreach (IGrouping<string, HookEntry> moment in book.Hooks.GroupBy(hook => hook.WhenWords))
        {
            page.Append("## ").Append(moment.Key).Append("\n\n");

            foreach (HookEntry hook in moment)
            {
                page.Append("- `").Append(hook.Script).Append('`')
                    .Append(hook.Arguments.Length > 0 ? $" {hook.Arguments}" : string.Empty)
                    .Append(hook.Blocks ? ": when it fails, the tool call is stopped" : string.Empty)
                    .Append(guardFiles.Contains(Path.GetFileName(hook.Script)) ? " (Theseus enforces: it installs this guard)" : string.Empty)
                    .Append('\n');
            }

            page.Append('\n');
        }

        Problems(page, book, _paths.Hooks);
        page.Append("## The guards Theseus installs\n\nOptions, Guards installs these for every session, whether or not the plugin is installed.\n\n");

        foreach (GuardDefinition guard in GuardCatalog.All)
        {
            page.Append("- **").Append(guard.Title).Append("**: ").Append(guard.Explanation).Append('\n');
        }

        return new MethodPage("hooks", "Hooks and guards", 0, page.ToString(), new MethodSource(_paths.Hooks));
    }

    /// <summary>What Theseus checks for itself, and where the pipeline files say otherwise.</summary>
    public MethodPage Enforced(MethodBook book, TheseusEnforcement enforcement)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(enforcement);

        StringBuilder page = new StringBuilder("# What Theseus enforces\n\n")
            .Append("Most of the method is advice that sessions are given. These are the parts Theseus checks for itself, from its own code.\n\n");

        foreach (EnforcedFact fact in enforcement.Facts())
        {
            page.Append("## ").Append(fact.Title).Append("\n\n").Append(fact.Text).Append("\n\n");
        }

        page.Append("## Where the pipeline files and Theseus disagree\n\n");
        List<string> disagreements = [.. book.Pipelines.SelectMany(enforcement.Disagreements)];

        if (disagreements.Count == 0)
        {
            page.Append("Nowhere: each pipeline file has the stages and gates Theseus runs, some under the names given above.\n");
        }
        else
        {
            foreach (string disagreement in disagreements)
            {
                page.Append("- ").Append(disagreement).Append('\n');
            }
        }

        return new MethodPage("enforced", "What Theseus enforces", 0, page.ToString(), null);
    }

    private static void Problems(StringBuilder page, MethodBook book, string under)
    {
        foreach (MethodProblem problem in book.Problems.Where(problem => problem.Path.StartsWith(under, StringComparison.Ordinal)))
        {
            page.Append("`").Append(problem.Path).Append("`: ").Append(problem.Text).Append("\n\n");
        }
    }
}
