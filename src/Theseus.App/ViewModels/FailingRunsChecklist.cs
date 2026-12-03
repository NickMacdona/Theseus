using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>The list of cards paused after failing runs, each ticked one to be resumed.</summary>
/// <param name="paused">The cards paused after failing runs.</param>
public sealed class FailingRunsChecklist(IReadOnlyList<WorkstreamCardViewModel> paused)
{
    /// <summary>The list, one row per card.</summary>
    public Checklist List => new("Cards paused after failing runs",
        "Each card ticked is resumed: unpaused, and its count of failed runs starts again. Nothing starts it; start it "
        + "yourself when the cause is fixed.",
        "Resume",
        [.. paused.Select(card => new ChecklistRow(card.Key, card.Title,
            $"Paused {card.Workstream.Breaker!.TrippedUtc.ToLocalTime():ddd HH:mm}",
            card.Workstream.Breaker.Said))],
        ticked => ticked.Count == 0 ? "Nothing ticked" : $"Resume {ticked.Count}");
}
