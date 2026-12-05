namespace Theseus.Model.Reporting;

/// <summary>One entry of a branch's reflog, or one commit on a trunk.</summary>
/// <param name="At">When it happened to the branch.</param>
/// <param name="Kind">What it did.</param>
/// <param name="Detail">A commit's subject, or the branch merged in or cut from; empty when the reflog does not say.</param>
public sealed record BranchReflogEntry(DateTimeOffset At, BranchReflogKind Kind, string Detail);
