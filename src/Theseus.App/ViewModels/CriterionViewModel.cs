using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// One criterion of an objective, ticked or not as the project file has it. Its box shows the state and cannot be
/// clicked: a criterion is ticked only by accepting the report that delivered it.
/// </summary>
/// <param name="Text">The criterion.</param>
/// <param name="IsTicked">Whether the file has it ticked.</param>
public sealed record CriterionViewModel(string Text, bool IsTicked)
{
    /// <summary>The criterion's box as the file has it, in the icon font: E73A ticked, E739 not (baseline W25).</summary>
    public string TickGlyph => IsTicked ? "" : "";

    /// <summary>The criterion's box as text, for a copy: <c>[x]</c> ticked, <c>[ ]</c> not.</summary>
    public string TickText => IsTicked ? "[x]" : "[ ]";

    /// <summary>On whom an unticked criterion waits, from its Waiting line: "Waiting for you: …"; empty otherwise (item 6).</summary>
    public string Waiting { get; init; } = string.Empty;

    /// <summary>Whether it says on whom it waits.</summary>
    public bool HasWaiting => Waiting.Length > 0;

    /// <summary>What a screen reader says for its tick: whether it is met, and the criterion.</summary>
    public string AccessibleName => $"{(IsTicked ? "Met" : "Not met")}: {Text}";

    /// <summary>What its box says on hover.</summary>
    public string ToolTip => IsTicked
        ? "Met: ticked when its report was accepted"
        : "Not met yet: ticked when you accept the report that delivers it";

    /// <summary>An objective's criteria, as the file has them.</summary>
    internal static IReadOnlyList<CriterionViewModel> Of(ProjectObjective objective, IReadOnlyCollection<string>? ownerNames = null) =>
    [
        .. objective.Criteria.Select(criterion => new CriterionViewModel(criterion.Text, criterion.IsTicked)
        {
            Waiting = criterion.IsTicked || criterion.Waiting is not { } waiting
                ? string.Empty
                : string.Join("; ", waiting.Asks
                    .GroupBy(ask => ask.IsWork ? "Waiting on work" : ask.Who(ownerNames ?? []) is { } who ? $"Waiting on {who}" : "Waiting for you")
                    .Select(group => $"{group.Key}: {string.Join("; ", group.Select(ask => ask.Asked(ownerNames ?? [])))}")),
        }),
    ];
}
