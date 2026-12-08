namespace Theseus.Core.Cards;

/// <summary>The folder that holds everything kept for one card.</summary>
public interface ICardFolders
{
    /// <summary>Removes the card's folder and everything in it. A card with no folder is not an error.</summary>
    Task RemoveAsync(string cardKey, CancellationToken cancellationToken);
}
