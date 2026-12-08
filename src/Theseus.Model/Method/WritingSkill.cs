namespace Theseus.Model.Method;

/// <summary>A writing skill of the method: what a session is told to do at a stage.</summary>
/// <param name="Name">Its name, such as <c>spec</c>.</param>
/// <param name="Description">When to use it, from its front matter.</param>
/// <param name="StagesLine">Which pipelines and stages it serves, in its own words; empty when it names none.</param>
/// <param name="Stages">The stage names that line marks as code, such as <c>spec</c> and <c>rule</c>.</param>
/// <param name="Source">Its file.</param>
public sealed record WritingSkill(string Name, string Description, string StagesLine, IReadOnlyList<string> Stages, MethodSource Source);
