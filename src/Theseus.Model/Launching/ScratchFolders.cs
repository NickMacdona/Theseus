namespace Theseus.Model.Launching;

/// <summary>
/// Where each coding step's throwaway worktree is, in Theseus's own scratch folder: a Tests card may break the change
/// there to show the tests catch it, or add a scratch test, without touching the branch under test. The holdout guard
/// lets a verifier write there and nowhere else new.
/// </summary>
/// <param name="Folder">The folder they are made in: Theseus's own scratch folder, which the guard requires.</param>
public sealed record ScratchFolders(string Folder)
{
    /// <summary>The variable a checking session finds its scratch worktree in, read by the holdout guard.</summary>
    public const string Variable = "THESEUS_SCRATCH";

    /// <summary>
    /// Added to the data folder's path to name the scratch folder, beside it and never inside it: a worktree is a copy of
    /// a whole repository, and the data folder is what every snapshot reads.
    /// </summary>
    public const string Suffix = "-scratch";

    /// <summary>A coding step's scratch worktree, by its building card's key.</summary>
    public string For(string builder) => Path.Combine(Folder, builder);
}
