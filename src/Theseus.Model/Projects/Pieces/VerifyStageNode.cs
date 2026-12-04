namespace Theseus.Model.Projects;

/// <summary>
/// Verify: passed when a pass of review and tests finds nothing to fix. Theseus runs the passes itself, so it offers no
/// action of its own.
/// </summary>
public sealed class VerifyStageNode : StageNode
{
    internal VerifyStageNode(StageNodeState state, string? reason, string recordName, bool isWritten, bool isSessionState,
        StageNodeContext context, IReadOnlyList<string> verifiers)
        : base(PipelineStage.Verify, "Verify", state, reason, recordName, isWritten, isSessionState, context)
    {
        Verifiers = verifiers;
    }

    /// <summary>The names of the verifier cards made before review and tests replaced them, in link order.</summary>
    public IReadOnlyList<string> Verifiers { get; }

    /// <inheritdoc />
    protected override IEnumerable<StageActionOffer> OwnActions() => [];
}
