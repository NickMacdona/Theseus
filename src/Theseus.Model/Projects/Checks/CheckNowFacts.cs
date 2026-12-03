namespace Theseus.Model.Projects;

/// <summary>Where a built piece's independent check stands, for <see cref="CheckNowStep.For"/>.</summary>
public sealed record CheckNowFacts
{
    /// <summary>Whether the owner stopped the project: Theseus starts none of its checks.</summary>
    public bool ProjectStopped { get; init; }

    /// <summary>Whether a check of the piece is already running or starting.</summary>
    public bool CheckRunning { get; init; }

    /// <summary>Whether a scenario's Checks line names the piece.</summary>
    public bool IsNamed { get; init; }

    /// <summary>Why its check cannot start though a scenario names it, such as its session still working; or null.</summary>
    public string? WhyNot { get; init; }

    /// <summary>Why no writer can run for the project, such as its folder missing; or null.</summary>
    public string? WhyNoWriter { get; init; }

    /// <summary>Whether the project has a scenario writer that is not archived.</summary>
    public bool WriterStands { get; init; }

    /// <summary>Whether that writer is running or starting.</summary>
    public bool WriterRunning { get; init; }

    /// <summary>Whether that writer is paused, blocked or stopped, by the owner or by itself.</summary>
    public bool WriterHeld { get; init; }

    /// <summary>What holds it, as the sentence says it, such as "is paused" or "was stopped by you"; "is paused" when null.</summary>
    public string? WriterHold { get; init; }
}
