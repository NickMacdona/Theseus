namespace Theseus.Model.Reporting;

/// <summary>One card's movement under an item.</summary>
/// <param name="CardKey">The card.</param>
/// <param name="Name">The card's part, by its role ("Verify (Core)") when the item gathers several cards, else null.</param>
/// <param name="Lines">What moved, oldest first.</param>
public sealed record StandupPart(string CardKey, string? Name, IReadOnlyList<StandupLine> Lines);
