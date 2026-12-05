namespace Theseus.Model.Projects;

/// <summary>What the status bar beside a phase or objective row shows: its written state, or that it waits for the user.</summary>
public enum RollupMark
{
    /// <summary>project.md writes no state in its heading.</summary>
    NoState,

    /// <summary>project.md says Done.</summary>
    Done,

    /// <summary>project.md says Under way.</summary>
    UnderWay,

    /// <summary>project.md says Next.</summary>
    Next,

    /// <summary>project.md says Later.</summary>
    Later,

    /// <summary>An item of Waits for you belongs to it, whatever its state.</summary>
    WaitingForYou,
}
