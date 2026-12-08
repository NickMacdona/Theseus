namespace Theseus.Model.Method;

/// <summary>A pipeline file of the method: the stages a piece of work goes through, in order.</summary>
/// <param name="Name">Its name, such as <c>feature</c>.</param>
/// <param name="Description">What it is for: the file's description, else its opening comment.</param>
/// <param name="Mode">Where it runs: <c>project</c> or <c>standalone</c>.</param>
/// <param name="Stages">Its stages, in order.</param>
/// <param name="Source">Its file.</param>
public sealed record MethodPipeline(string Name, string Description, string? Mode, IReadOnlyList<PipelineStageText> Stages, MethodSource Source);
