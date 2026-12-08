namespace Theseus.Core.Cards;

public sealed class CardFolders : ICardFolders
{
    private readonly CardPaths _paths;

    public CardFolders(string cardsRoot) => _paths = new CardPaths(cardsRoot);

    /// <inheritdoc />
    public Task RemoveAsync(string cardKey, CancellationToken cancellationToken)
    {
        string folder = _paths.FolderFor(cardKey);

        return Task.Run(() =>
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }, cancellationToken);
    }
}
