using System.Text;

namespace Theseus.Model.Method;

/// <summary>The Pipelines page and a page for each pipeline: its diagram, where Theseus disagrees, and its stages.</summary>
/// <param name="enforcement">What Theseus checks for itself.</param>
/// <param name="diagrams">Draws each pipeline.</param>
public sealed class PipelinePages(TheseusEnforcement enforcement, MethodDiagrams diagrams)
{
    private readonly MethodPaths _paths = new();

    /// <summary>The Pipelines page, then one page for each pipeline file, read or not.</summary>
    public IEnumerable<MethodPage> Of(MethodBook book)
    {
        ArgumentNullException.ThrowIfNull(book);

        StringBuilder list = new StringBuilder("# Pipelines\n\n")
            .Append("Each pipeline is a file in ").Append(_paths.Pipelines)
            .Append(": the stages a piece of work goes through, in order, who does each, what each produces, and the gate after it, which says what must be true before the work moves on.\n\n");

        foreach (MethodPipeline pipeline in book.Pipelines)
        {
            list.Append("- [").Append(pipeline.Name).Append("](").Append(MethodPage.Scheme).Append(":pipeline/").Append(pipeline.Name)
                .Append("): ").Append(pipeline.Description).Append('\n');
        }

        yield return new MethodPage("pipelines", "Pipelines", 0, list.ToString(), new MethodSource(_paths.Pipelines));

        foreach (MethodPipeline pipeline in book.Pipelines)
        {
            yield return new MethodPage("pipeline/" + pipeline.Name, pipeline.Name, 1, Page(pipeline, book.Skills), pipeline.Source);
        }

        foreach (MethodProblem problem in book.Problems.Where(problem => problem.Path.StartsWith(_paths.Pipelines + "/", StringComparison.Ordinal)))
        {
            string name = problem.Path[(problem.Path.LastIndexOf('/') + 1)..];
            yield return new MethodPage("pipeline/" + name, name, 1, $"# {name}\n\n{problem.Text}\n", new MethodSource(problem.Path, problem.Line));
        }
    }

    private string Page(MethodPipeline pipeline, IReadOnlyList<WritingSkill> skills)
    {
        StringBuilder page = new StringBuilder($"# The {pipeline.Name} pipeline\n\n");
        page.Append(pipeline.Description).Append("\n\n");

        if (pipeline.Mode is { Length: > 0 } mode)
        {
            page.Append(mode == "standalone" ? "It runs on its own, outside any project.\n\n" : $"It runs inside a {mode}.\n\n");
        }

        page.Append("Its stages in order, and the gate after each:\n\n```mermaid\n").Append(diagrams.Pipeline(pipeline)).Append("\n```\n\n");

        IReadOnlyList<string> disagreements = enforcement.Disagreements(pipeline);

        if (disagreements.Count == 0)
        {
            IReadOnlyList<string> renamed = enforcement.Renamed(pipeline);
            page.Append(renamed.Count == 0
                ? "Theseus runs the same stages as this file.\n\n"
                : $"Theseus runs the same stages as this file, naming some of them its own way on the board: {string.Join(", ", renamed)}.\n\n");
        }
        else
        {
            page.Append("**Theseus and this file disagree:**\n\n");

            foreach (string disagreement in disagreements)
            {
                page.Append("- ").Append(disagreement).Append('\n');
            }

            page.Append('\n');
        }

        page.Append("## Its stages\n\n");

        for (int index = 0; index < pipeline.Stages.Count; index++)
        {
            Stage(page, index + 1, pipeline, pipeline.Stages[index], skills);
        }

        return page.ToString();
    }

    private void Stage(StringBuilder page, int number, MethodPipeline pipeline, PipelineStageText stage, IReadOnlyList<WritingSkill> skills)
    {
        page.Append("### ").Append(number).Append(". ").Append(stage.Id).Append("\n\n");

        if (stage.Role is { Length: > 0 } role)
        {
            page.Append("- Who does it: ").Append(role)
                .Append(stage.IndependentOf is { Length: > 0 } apart ? $", not the {apart}" : string.Empty).Append('\n');
        }

        if (stage.When is { Length: > 0 } when)
        {
            page.Append("- Runs only when: ").Append(when).Append('\n');
        }

        if (stage.Produces is { Length: > 0 } produces)
        {
            page.Append("- What it produces: ").Append(produces).Append('\n');
        }

        if (stage.Outputs.Count > 0)
        {
            page.Append("- What it writes: ").Append(string.Join("; ", stage.Outputs)).Append('\n');
        }

        page.Append("- The gate after it: ").Append(stage.Gate.Sentence)
            .Append(enforcement.Enforces(pipeline, stage) ? " (Theseus enforces)" : string.Empty).Append('\n');
        page.Append("- Skipping it: ").Append(stage.Skip is null or "never" ? "never" : "only " + stage.Skip).Append('\n');

        List<WritingSkill> used = [.. skills.Where(skill => skill.Stages.Contains(stage.Id))];

        if (used.Count > 0)
        {
            page.Append("- Writing skill: ")
                .Append(string.Join(", ", used.Select(skill => $"[{skill.Name}]({MethodPage.Scheme}:skills)"))).Append('\n');
        }

        page.Append('\n');
    }
}
