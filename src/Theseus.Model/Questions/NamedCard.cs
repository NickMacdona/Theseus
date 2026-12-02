namespace Theseus.Model.Questions;

/// <summary>A card a code in a question may name: its key, and its title as the board shows it.</summary>
/// <param name="Key">The card's key.</param>
/// <param name="Title">The card's title.</param>
public sealed record NamedCard(string Key, string Title);
