using Theseus.Model.Domain;
using Theseus.Model.Launching;

namespace Theseus.Model.Running;

/// <summary>A card handed to the runner to run headless, with everything its launch was given.</summary>
/// <param name="Workstream">The card, as it was when started.</param>
/// <param name="Spec">Its launch, built exactly as a tab's is.</param>
/// <param name="Reason">What asked for it.</param>
/// <param name="StopText">What it is told when asked to stop.</param>
public sealed record HeadlessSubmission(Workstream Workstream, LaunchSpec Spec, RunReason Reason, string StopText)
{
    /// <summary>The project's piece of work the card is on, when known.</summary>
    public string? Piece { get; init; }

    /// <summary>
    /// For a scenario writer, the built work it was started to write test cases for, by slug: Theseus's retries follow
    /// these runs, not its own lifetime (checks-run-by-themselves, 2026-11-28). Empty otherwise.
    /// </summary>
    public IReadOnlyList<string> ForWork { get; init; } = [];
}
