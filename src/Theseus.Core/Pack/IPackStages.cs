namespace Theseus.Core.Pack;

/// <summary>
/// The pack's stages, as other features see them. A stage is a board lane with attributes, matched to
/// a lane the loose way lane names are matched. With no pack loaded there are no stages.
/// </summary>
public interface IPackStages
{
    IReadOnlyList<StageFacts> All { get; }

    /// <summary>The stage the lane is, or null when the lane is not a pack stage.</summary>
    StageFacts? StageFor(string? laneName);
}

/// <summary>One stage, with its facts in the order the pack wrote them and every relative path resolved against the pack root.</summary>
public sealed record StageFacts(string Name, IReadOnlyList<string> HoldsLocks, IReadOnlyList<KeyValuePair<string, string>> Facts)
{
    /// <summary>What a session is told about the stage its card is in: the stage's name and each fact as <c>name: value</c>.</summary>
    public string Line =>
        string.Concat([$"Stage: {Name}.", .. Facts.Select(fact => $" {fact.Key}: {fact.Value}.")]);
}
