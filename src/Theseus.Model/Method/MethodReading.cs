using System.Text.RegularExpressions;

namespace Theseus.Model.Method;

/// <summary>Reads a method folder into a <see cref="MethodBook"/>; a file that cannot be read becomes a problem, not a stop.</summary>
/// <param name="files">Reads the folder's files.</param>
public sealed partial class MethodReading(IMethodFiles files)
{
    private readonly MethodPaths _paths = new();

    /// <summary>The method in a folder as it is on disk now.</summary>
    public MethodBook Read(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);

        IReadOnlyList<MethodFile> all = files.Read(folder);
        List<MethodProblem> problems = [];
        MethodFile? readme = all.FirstOrDefault(file => file.Path == _paths.Readme);

        List<RuleGroup> groups = [];

        if (readme is not null)
        {
            groups.AddRange(Each(readme, problems, file => new ReadmeRules().Of(file)) ?? []);
        }

        foreach (MethodFile file in all.Where(_paths.IsRulesFile))
        {
            if (Each(file, problems, each => new WhyRules().Of(each)) is { } group)
            {
                groups.Add(group);
            }
        }

        List<MethodPipeline> pipelines = [.. all
            .Where(file => file.Folder == _paths.Pipelines && file.Name.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase))
            .Select(file => Each(file, problems, each => new PipelineReading().Read(each)))
            .OfType<MethodPipeline>()];

        List<WritingSkill> skills = [.. all
            .Where(file => file.Path.StartsWith(_paths.Skills + "/", StringComparison.Ordinal) && file.Name == "SKILL.md")
            .Select(file => Each(file, problems, each => new WritingSkillReading().Read(each)))
            .OfType<WritingSkill>()
            .OrderBy(skill => skill.Name, StringComparer.Ordinal)];

        (string Description, IReadOnlyList<HookEntry> Hooks) hooks = (string.Empty, []);

        if (all.FirstOrDefault(file => file.Path == _paths.Hooks) is { } hooksFile)
        {
            try
            {
                hooks = new MethodHooks().Read(hooksFile);
            }
            catch (MethodFormatException exception)
            {
                problems.Add(new MethodProblem(hooksFile.Path, exception.Line, exception.Message));
            }
        }

        string? version = readme is null ? null : Version().Match(readme.Text) is { Success: true } match ? match.Groups[1].Value : null;

        return new MethodBook(folder, version, readme, groups, pipelines, skills, hooks.Description, hooks.Hooks, all, problems);
    }

    private static T? Each<T>(MethodFile file, List<MethodProblem> problems, Func<MethodFile, T> read)
        where T : class
    {
        try
        {
            return read(file);
        }
        catch (MethodFormatException exception)
        {
            problems.Add(new MethodProblem(file.Path, exception.Line, exception.Message));

            return default;
        }
    }

    [GeneratedRegex(@"\*\*Version:\*\*\s*`([^`]+)`")]
    private static partial Regex Version();
}
