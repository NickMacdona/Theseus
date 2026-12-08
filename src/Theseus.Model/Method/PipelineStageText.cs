namespace Theseus.Model.Method;

/// <summary>One stage of a pipeline, as its file writes it.</summary>
/// <param name="Id">Its name, such as <c>spec</c>.</param>
/// <param name="Role">Who does it.</param>
/// <param name="When">When it runs, for a stage that runs only sometimes.</param>
/// <param name="Produces">What it produces, in the file's words.</param>
/// <param name="Outputs">The records it writes.</param>
/// <param name="Gate">Its gate.</param>
/// <param name="Skip">When it may be skipped, in the file's words; null when the file says nothing.</param>
/// <param name="IndependentOf">Whom it must be done apart from, such as the implementer.</param>
/// <param name="Source">Where it is written.</param>
public sealed record PipelineStageText(
    string Id,
    string? Role,
    string? When,
    string? Produces,
    IReadOnlyList<string> Outputs,
    StageGate Gate,
    string? Skip,
    string? IndependentOf,
    MethodSource Source);
