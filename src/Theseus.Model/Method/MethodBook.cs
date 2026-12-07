namespace Theseus.Model.Method;

/// <summary>The method as one reading of its folder found it.</summary>
/// <param name="Folder">The folder it was read from.</param>
/// <param name="Version">The kit's version from the README's <c>**Version:**</c> line, or null.</param>
/// <param name="Readme">The README, or null when the folder has none.</param>
/// <param name="RuleGroups">The rule groups: the README's, then each other rules file's.</param>
/// <param name="Pipelines">The pipelines that could be read, in file order.</param>
/// <param name="Skills">The writing skills that could be read, by name.</param>
/// <param name="HooksDescription">What the hooks file says it does.</param>
/// <param name="Hooks">What the hooks run.</param>
/// <param name="Files">Every file read, by path.</param>
/// <param name="Problems">The files that could not be read, and why.</param>
public sealed record MethodBook(
    string Folder,
    string? Version,
    MethodFile? Readme,
    IReadOnlyList<RuleGroup> RuleGroups,
    IReadOnlyList<MethodPipeline> Pipelines,
    IReadOnlyList<WritingSkill> Skills,
    string HooksDescription,
    IReadOnlyList<HookEntry> Hooks,
    IReadOnlyList<MethodFile> Files,
    IReadOnlyList<MethodProblem> Problems)
{
    /// <summary>A file read, by its path, or null.</summary>
    public MethodFile? File(string path) => Files.FirstOrDefault(file => string.Equals(file.Path, path, StringComparison.OrdinalIgnoreCase));

    /// <summary>The files under a folder, by path.</summary>
    public IReadOnlyList<MethodFile> FilesUnder(string folder) =>
        [.. Files.Where(file => file.Path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase))];

    /// <summary>The problem with a file, or null when it was read.</summary>
    public MethodProblem? ProblemWith(string path) =>
        Problems.FirstOrDefault(problem => string.Equals(problem.Path, path, StringComparison.OrdinalIgnoreCase));
}
