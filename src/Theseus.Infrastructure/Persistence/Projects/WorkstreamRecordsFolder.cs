using Theseus.Model.Projects;

namespace Theseus.Infrastructure.Persistence.Projects;

/// <summary>Reads a slug's <c>work\&lt;slug&gt;\</c> folder in a project home, as plain files (1.1b AC 2 and 4).</summary>
public sealed class WorkstreamRecordsFolder
{
    /// <summary>Reads one slug's artefacts.</summary>
    /// <param name="projectFolder">The project home.</param>
    /// <param name="project">The project, as read from its project.md.</param>
    /// <param name="slug">The slug.</param>
    public WorkstreamArtefacts Read(string projectFolder, ProjectFile project, string slug)
    {
        ArgumentNullException.ThrowIfNull(projectFolder);
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(slug);

        string folder = Path.Combine(projectFolder, WorkstreamArtefacts.WorkFolder, slug);

        if (!Directory.Exists(folder))
        {
            return WorkstreamArtefacts.NotStarted(slug);
        }

        HashSet<string> files = Directory.EnumerateFiles(folder)
            .Select(Path.GetFileName)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        string? Text(string name) => files.Contains(name) ? File.ReadAllText(Path.Combine(folder, name)) : null;

        string? spec = Text("spec.md");
        string? fix = Text("fix.md");
        string? rule = BugArtefacts.RuleText(fix);

        return new WorkstreamArtefacts(slug, new WorkstreamSource(folder), files)
        {
            FixText = fix,
            SpecText = spec,
            EvidenceText = Text("evidence.md"),
            SpecHash = spec is null ? null : SpecIdentity.Hash(spec),
            RuleHash = rule is null ? null : SpecIdentity.Hash(rule),
            IsBeforeKit = project.BeforeKit.Contains(slug),
            Skipped = SkippedStages.Read(Text(SkippedStages.FileName)),
            Checks = files.Contains(StepCheckRecords.PassesFile) || files.Contains(StepCheckRecords.CurrentFile)
                ? new StepCheckRecords(folder).Read()
                : new CheckHistory([]),
        };
    }
}
