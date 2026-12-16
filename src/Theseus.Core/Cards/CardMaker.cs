using Theseus.Core.Abstractions;
using Theseus.Core.Colour;
using Theseus.Core.Domain;

namespace Theseus.Core.Cards;

/// <summary>A card to make. Every text is written as given.</summary>
/// <param name="Prompt">The words the card's first session opens with.</param>
public sealed record NewCard(string Title, string WorkingDirectory, IReadOnlyList<string> AddDirectories, string Prompt)
{
    /// <summary>The colour already shown to whoever is making the card, or null to have one chosen.</summary>
    public string? ColourHex { get; init; }

    /// <summary>Issue keys the card shows from the start.</summary>
    public IReadOnlyList<string> Issues { get; init; } = [];
}

/// <summary>
/// The single place a card comes into being: a plan file under a key of its own. The new-card form,
/// a split and an approved proposal all make their cards here; none writes a plan file itself.
/// </summary>
public interface ICardMaker
{
    /// <summary>Writes the card's plan file. Reads and writes files: call off the UI thread where one matters.</summary>
    /// <returns>The new card's key.</returns>
    string Make(NewCard card);
}

public sealed class CardMaker(IPlanStore plans, ITabColourAllocator colours, Func<DateTimeOffset> now) : ICardMaker
{
    public string Make(NewCard card)
    {
        ArgumentNullException.ThrowIfNull(card);

        IReadOnlyList<string> keys = plans.Keys();
        string key = WorkstreamKey.Unique(card.Title, keys);
        string colour = card.ColourHex ?? colours.Allocate(new ColourAllocationState(ColoursInUse(keys), []));

        plans.Write(key, new SessionPlan(keys.Count + 1, card.Title, colour, card.WorkingDirectory, [.. card.AddDirectories], null,
            now().ToLocalTime().ToString("s"), card.Prompt)
        {
            JiraKeys = [.. card.Issues],
        });

        return key;
    }

    private IReadOnlyList<string> ColoursInUse(IReadOnlyList<string> keys) =>
        [.. keys
            .Select(key => plans.TryRead(key)?.Color)
            .Where(colour => !string.IsNullOrWhiteSpace(colour))
            .Select(colour => colour!)];
}
