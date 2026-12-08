namespace Theseus.Model.Projects;

/// <summary>The pass under way, with whichever halves have reported: kept in <c>checks-pass.json</c> until both have.</summary>
/// <param name="Pass">Its number, from 1.</param>
/// <param name="Review">The reviewer's half, once reported.</param>
/// <param name="Tests">The tester's half, once reported.</param>
public sealed record PassInProgress(int Pass, ReviewHalf? Review = null, TestsHalf? Tests = null)
{
    /// <summary>The finished pass, once both halves are in; otherwise null.</summary>
    public CheckPass? Finished => Review is { } review && Tests is { } tests ? new CheckPass(Pass, review, tests) : null;

    /// <summary>Why a card of the pass could not be made or started, so nothing runs it until it is started again; null while it can run.</summary>
    public string? Stalled { get; init; }
}
