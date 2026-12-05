namespace Theseus.Model.Reporting;

/// <summary>What one entry of a branch's reflog did to the branch.</summary>
public enum BranchReflogKind
{
    /// <summary>The branch was cut; the detail is what from.</summary>
    Created,

    /// <summary>A commit of the card's own, amended, cherry-picked or reverted included; the detail is its subject.</summary>
    Commit,

    /// <summary>Another branch was merged in with a merge commit; the detail is which, when the reflog says.</summary>
    Merge,

    /// <summary>The branch was moved forward to another; the detail is which, when the reflog says.</summary>
    FastForward,

    /// <summary>A reset, rebase or anything else, which the standup does not count.</summary>
    Other,
}
