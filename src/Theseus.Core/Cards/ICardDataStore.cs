namespace Theseus.Core.Cards;

/// <summary>
/// Per-card data a feature keeps, one file per card and section. A feature owns its section name
/// and the shape stored under it; nothing here is shared between features.
/// </summary>
public interface ICardDataStore
{
    /// <summary>The section's value, or the default when the card has none.</summary>
    /// <exception cref="CardDataException">The file is unreadable or written by another schema version.</exception>
    Task<T?> ReadAsync<T>(string cardKey, string section, CancellationToken cancellationToken);

    Task WriteAsync<T>(string cardKey, string section, T value, CancellationToken cancellationToken);

    /// <summary>The keys of every card that has this section.</summary>
    Task<IReadOnlyList<string>> CardsWithAsync(string section, CancellationToken cancellationToken);
}
