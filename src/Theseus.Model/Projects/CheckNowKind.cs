namespace Theseus.Model.Projects;

/// <summary>What Check it now does for a built piece: the next step of its independent check, or nothing, with why.</summary>
public enum CheckNowKind
{
    /// <summary>Nothing can be done now; the sentence says the one reason.</summary>
    Cannot,

    /// <summary>The check is already running, or its writer is already writing: nothing to start.</summary>
    Underway,

    /// <summary>A scenario names the piece: start its independent check.</summary>
    StartCheck,

    /// <summary>No scenario names it and the project has no writer: make one and start it.</summary>
    MakeWriter,

    /// <summary>No scenario names it and the project's writer is idle: start it.</summary>
    StartWriter,

    /// <summary>The writer is paused or stopped by the owner, or by itself: ask before starting it, never override him.</summary>
    AskToStartWriter,
}
