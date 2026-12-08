using System.Text;
using Theseus.Model.Guards;

namespace Theseus.Model.Method;

/// <summary>The Method screen's diagrams, as Mermaid, built from the method as read: so an edit to a file redraws them.</summary>
/// <param name="enforcement">What Theseus checks for itself.</param>
public sealed class MethodDiagrams(TheseusEnforcement enforcement)
{
    private const string Enforced = "Theseus enforces";
    private readonly MermaidText _text = new();
    private readonly MethodPaths _paths = new();

    /// <summary>The overview: rules, project format, pipelines and their gates, writing skills, templates and hooks.</summary>
    public string Overview(MethodBook book)
    {
        ArgumentNullException.ThrowIfNull(book);

        StringBuilder mermaid = new StringBuilder("flowchart TD\n");
        Line(mermaid, $"Kit[{_text.Label($"The method kit{(book.Version is null ? string.Empty : ", " + book.Version)}", _paths.Readme)}]");

        if (book.RuleGroups.Count > 0)
        {
            Line(mermaid, $"Kit --> Rules[{_text.Label("Rules", string.Join(" · ", book.RuleGroups.Select(group => group.Title.ToLowerInvariant())))}]");
        }

        MethodFile? format = book.File(_paths.ProjectFormat);

        if (format is not null)
        {
            Line(mermaid, $"Kit --> Format[{_text.Label("Project format", _paths.ProjectFormat + ": phases, objectives, criteria, rounds")}]");
        }

        Pipelines(mermaid, book);

        if (format is not null)
        {
            FormatParts(mermaid, format);
        }

        if (book.Skills.Count > 0)
        {
            Line(mermaid, $"Skills[{_text.Label("Writing skills, " + _paths.Skills, string.Join(", ", book.Skills.Select(skill => skill.Name)))}] -. used at each stage .-> Pipes");
        }

        IReadOnlyList<MethodFile> starter = book.FilesUnder(_paths.Starter);

        if (starter.Count > 0 && format is not null)
        {
            Line(mermaid, $"Starter[{_text.Label("Templates, " + string.Join(", ", starter.Select(file => file.Path)))}] -. a new project begins from .-> Format");
        }

        Hooks(mermaid, book);

        return mermaid.ToString().TrimEnd();
    }

    /// <summary>One pipeline: its stages in order, each gate where it stands.</summary>
    public string Pipeline(MethodPipeline pipeline)
    {
        ArgumentNullException.ThrowIfNull(pipeline);

        StringBuilder mermaid = new StringBuilder("flowchart TD\n");

        for (int index = 0; index < pipeline.Stages.Count; index++)
        {
            PipelineStageText stage = pipeline.Stages[index];
            string label = stage.When is { Length: > 0 } when
                ? _text.Label(stage.Id, "only when " + _text.Shortened(when, 60))
                : _text.Label(stage.Id);
            Line(mermaid, $"S{index}[{label}]");

            string from = $"S{index}";

            if (stage.Gate.IsGate)
            {
                string passes = stage.Gate.PassesWhen is { Length: > 0 } text ? ": " + _text.Shortened(text, 90) : string.Empty;
                string[] lines = enforcement.Enforces(pipeline, stage)
                    ? [stage.Gate.Words + passes, Enforced]
                    : [stage.Gate.Words + passes];
                Line(mermaid, $"S{index} --> G{index}{{{{{_text.Label(lines)}}}}}");
                from = $"G{index}";
            }

            if (index + 1 < pipeline.Stages.Count)
            {
                Line(mermaid, $"{from} --> S{index + 1}");
            }
        }

        return mermaid.ToString().TrimEnd();
    }

    private void Pipelines(StringBuilder mermaid, MethodBook book)
    {
        if (book.Pipelines.Count == 0)
        {
            return;
        }

        Line(mermaid, $"Kit --> Pipes[{_text.Label("Pipelines", _paths.Pipelines)}]");

        List<string> owner = [];
        List<string> evidence = [];
        List<string> enforcedEvidence = [];
        bool ownerEnforced = false;

        for (int index = 0; index < book.Pipelines.Count; index++)
        {
            MethodPipeline pipeline = book.Pipelines[index];
            bool gated = pipeline.Stages.Any(stage => stage.Gate.IsGate);
            string stages = string.Join(" → ", pipeline.Stages.Select(stage => stage.Id));
            Line(mermaid, $"Pipes --> P{index}[{_text.Label(pipeline.Name, gated ? stages : stages + "; no gates")}]");

            foreach (PipelineStageText stage in pipeline.Stages.Where(stage => stage.Gate.IsGate))
            {
                bool enforced = enforcement.Enforces(pipeline, stage);

                if (stage.Gate.IsHuman)
                {
                    Add(owner, stage.Id);
                    ownerEnforced |= enforced;
                }
                else
                {
                    Add(evidence, stage.Id);

                    if (enforced)
                    {
                        Add(enforcedEvidence, stage.Id);
                    }
                }
            }
        }

        if (owner.Count > 0)
        {
            Line(mermaid, $"OwnerGate{{{{{_text.Label(ownerEnforced ? ["Owner's gate: " + string.Join(" or ", owner), Enforced] : ["Owner's gate: " + string.Join(" or ", owner)])}}}}}");
        }

        if (evidence.Count > 0)
        {
            string[] lines = enforcedEvidence.Count > 0
                ? ["Evidence gates: " + string.Join(", ", evidence), string.Join(", ", enforcedEvidence) + ": " + Enforced]
                : ["Evidence gates: " + string.Join(", ", evidence)];
            Line(mermaid, $"Evidence{{{{{_text.Label(lines)}}}}}");
        }

        for (int index = 0; index < book.Pipelines.Count; index++)
        {
            IEnumerable<PipelineStageText> gates = book.Pipelines[index].Stages.Where(stage => stage.Gate.IsGate).ToList();

            if (gates.Any(stage => stage.Gate.IsHuman))
            {
                Line(mermaid, $"P{index} --> OwnerGate");
            }

            if (gates.Any(stage => !stage.Gate.IsHuman))
            {
                Line(mermaid, $"P{index} --> Evidence");
            }
        }
    }

    private void FormatParts(StringBuilder mermaid, MethodFile format)
    {
        IReadOnlyList<MarkdownSection> sections = new MarkdownSections(2).Of(format.Text);

        if (sections.Any(section => section.Heading == "Rounds"))
        {
            Line(mermaid, $"Format --> Rounds[{_text.Label("Rounds: the requirements changed and work went back to research")}]");
        }

        if (sections.Any(section => section.Heading.StartsWith("The owner's gates", StringComparison.Ordinal)))
        {
            Line(mermaid, $"Format --> Trunk{{{{{_text.Label("Owner's gate: the primary branch's pull request into the trunk", "the trunk guard enforces")}}}}}");
        }
    }

    private void Hooks(StringBuilder mermaid, MethodBook book)
    {
        if (book.Hooks.Count == 0)
        {
            return;
        }

        Line(mermaid, $"Hooks[{_text.Label("Hooks, " + _paths.Hooks)}]");
        HashSet<string> guardFiles = [.. GuardCatalog.All.Select(guard => guard.Guard.FileName)];
        int index = 0;

        foreach (IGrouping<string, HookEntry> moment in book.Hooks.GroupBy(hook => hook.WhenWords))
        {
            List<string> scripts = [.. moment.Select(hook => (Path.GetFileName(hook.Script) + " " + hook.Arguments).Trim()).Distinct()];
            bool guards = moment.Any(hook => guardFiles.Contains(Path.GetFileName(hook.Script)));
            string[] lines = guards ? [moment.Key + ":", string.Join(", ", scripts), Enforced] : [moment.Key + ":", string.Join(", ", scripts)];
            Line(mermaid, $"Hooks --> H{index}[{_text.Label(lines)}]");

            if (book.RuleGroups.Count > 0 && moment.Any(hook => hook.Script.EndsWith("session-rules.js", StringComparison.Ordinal)))
            {
                Line(mermaid, $"H{index} -. puts in every session .-> Rules");
            }

            index++;
        }
    }

    private static void Add(List<string> list, string item)
    {
        if (!list.Contains(item))
        {
            list.Add(item);
        }
    }

    private static void Line(StringBuilder mermaid, string line) => mermaid.Append("  ").Append(line).Append('\n');
}
