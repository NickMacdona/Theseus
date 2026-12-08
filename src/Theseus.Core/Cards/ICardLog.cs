namespace Theseus.Core.Cards;

/// <summary>An append-only history per card, shared by every feature that has something to record.</summary>
public interface ICardLog
{
    Task AppendAsync(string cardKey, CardLogEntry entry, CancellationToken cancellationToken);

    /// <summary>Every entry, oldest first. Empty when the card has no log.</summary>
    /// <exception cref="CardDataException">A line of the log cannot be read.</exception>
    IAsyncEnumerable<CardLogEntry> ReadAsync(string cardKey, CancellationToken cancellationToken);
}
