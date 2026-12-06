using Theseus.Model.Guards;
using Theseus.Model.Locks;
using Theseus.Model.Projects;

namespace Theseus.Model.Method;

/// <summary>
/// What Theseus itself checks of the method, from its own code, and where a pipeline file says otherwise. Theseus runs on
/// its own stage lists, not on the pipeline files, so a file that disagrees changes what sessions are told and nothing
/// that Theseus checks.
/// </summary>
public sealed class TheseusEnforcement
{
    private const string Freeform = "work";

    /// <summary>The stages Theseus shows for a pipeline, by name, or null for a pipeline it does not run.</summary>
    public IReadOnlyList<string>? StagesOf(string pipeline)
    {
        if (!Enum.TryParse(pipeline, true, out PipelineKind kind) || !Enum.IsDefined(kind))
        {
            return null;
        }

        return kind == PipelineKind.Freeform ? [Freeform] : [.. StageCalculator.StagesOf(kind).Select(stage => stage.ToString().ToLowerInvariant())];
    }

    /// <summary>Whether Theseus itself holds work at this stage's gate.</summary>
    public bool Enforces(MethodPipeline pipeline, PipelineStageText stage)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(stage);

        return StagesOf(pipeline.Name) is not null
               && SkippedStages.StageNamed(stage.Id) is PipelineStage.Spec or PipelineStage.Verify
               && stage.Gate.IsGate;
    }

    /// <summary>The file's stages that Theseus shows under another name, as "fix is its implement"; empty when none.</summary>
    public IReadOnlyList<string> Renamed(MethodPipeline pipeline)
    {
        ArgumentNullException.ThrowIfNull(pipeline);

        return [.. pipeline.Stages
            .Select(stage => (stage.Id, Shown: SkippedStages.StageNamed(stage.Id)?.ToString().ToLowerInvariant()))
            .Where(each => each.Shown is not null && each.Shown != each.Id)
            .Select(each => $"{each.Id} is its {each.Shown}")];
    }

    /// <summary>Where the file and what Theseus runs disagree, each in a sentence; empty when they agree.</summary>
    public IReadOnlyList<string> Disagreements(MethodPipeline pipeline)
    {
        ArgumentNullException.ThrowIfNull(pipeline);

        string file = pipeline.Source.Path[(pipeline.Source.Path.LastIndexOf('/') + 1)..];

        if (StagesOf(pipeline.Name) is not { } theseus)
        {
            return [$"Theseus does not run a pipeline called '{pipeline.Name}': a project objective naming it is not read."];
        }

        List<string> said = [];
        HashSet<string> covered = [];
        bool freeform = pipeline.Name.Equals(nameof(PipelineKind.Freeform), StringComparison.OrdinalIgnoreCase);

        foreach (PipelineStageText stage in pipeline.Stages)
        {
            string? known = freeform
                ? (stage.Id == Freeform ? Freeform : null)
                : SkippedStages.StageNamed(stage.Id)?.ToString().ToLowerInvariant();

            if (known is null)
            {
                said.Add($"{file} names a stage '{stage.Id}' that Theseus does not know: Theseus will not show it on the board.");
            }
            else if (!theseus.Contains(known))
            {
                said.Add($"{file} has a stage '{stage.Id}' that Theseus does not show for a {pipeline.Name}.");
            }
            else
            {
                covered.Add(known);
                said.AddRange(GateDisagreement(file, stage, known));
            }
        }

        said.AddRange(theseus.Where(stage => !covered.Contains(stage))
            .Select(stage => $"Theseus shows a {stage} stage for a {pipeline.Name} that {file} does not have."));

        return said;
    }

    /// <summary>What Theseus checks for itself, in plain words.</summary>
    public IReadOnlyList<EnforcedFact> Facts()
    {
        string feature = string.Join(" → ", StagesOf(nameof(PipelineKind.Feature)) ?? []);
        string bug = string.Join(" → ", StagesOf(nameof(PipelineKind.Bug)) ?? []);

        List<EnforcedFact> facts =
        [
            new("The spec gate",
                "Work stays at its spec, or a bug at its rule, until the owner accepts it as it reads now. Theseus records the acceptance against the spec's content, so a spec edited after it was accepted must be accepted again. A session cannot record it: it reports the owner's words, and the owner confirms on the board."),
            new("The verify gate",
                "Verify passes only on evidence: the last evidence block in evidence.md says pass, or the step's review and tests have agreed. Claims a session writes about gates in that block are never taken as proof."),
            new("Stages that cannot be skipped",
                $"A session tells Theseus which stage it is at. Theseus refuses a stage its pipeline does not have, and refuses to skip a feature's spec or any verify stage. The stages it shows: a feature, {feature}; a bug, {bug} (its research is the reproduction, its spec the rule, its implement the fix); freeform work, one stage."),
            new("Reports",
                "The owner accepts an objective's finished report, and any report outside a project's steps. A report between an objective's steps is accepted by Theseus itself, once that step's review and tests agree."),
            new("Diagrams",
                "Theseus draws every diagram in a report when it is filed, tells the session which do not draw and why, and does not accept a report between steps while one fails."),
            new("Locks",
                $"Theseus holds the machine's shared locks: {LockNames.Tests}, {LockNames.DevStack} and {LockNames.Llama}. Only the owner reorders, cancels or releases one, from the board."),
        ];

        facts.AddRange(GuardCatalog.All.Select(guard => new EnforcedFact(guard.Title, guard.Explanation + " Installed from Options, Guards.")));
        facts.Add(new EnforcedFact("What stays advice",
            "Theseus runs on its own stage lists, not on the pipeline files: a change to a pipeline file changes what sessions are told, not what Theseus checks. Of research, plan, review and lessons, Theseus checks only that each record exists."));

        return facts;
    }

    private static IEnumerable<string> GateDisagreement(string file, PipelineStageText stage, string known)
    {
        if (known == "spec" && !stage.Gate.IsHuman)
        {
            yield return $"Theseus holds work at the owner's gate after '{stage.Id}'; {file} gives it: {stage.Gate.Words}.";
        }

        if (known == "verify" && !string.Equals(stage.Gate.Kind, "evidence", StringComparison.OrdinalIgnoreCase))
        {
            yield return $"Theseus passes '{stage.Id}' only on evidence; {file} gives it: {stage.Gate.Words}.";
        }
    }
}
