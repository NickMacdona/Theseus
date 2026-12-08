using System.IO;
using Theseus.Core.Cards;
using Theseus.Core.Diagnostics;

namespace Theseus.App.Features;

/// <summary>Removes what is kept for a card once the card has been deleted for good.</summary>
internal sealed class CardCleanup(ICardFolders folders, Action<string> notice)
{
    public async Task RemovedAsync(string cardKey, CancellationToken cancellationToken)
    {
        try
        {
            await folders.RemoveAsync(cardKey, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The card itself is already gone and cannot be brought back to retry, so the leftover
            // folder is reported where the user is looking, not only in the log.
            TheseusLog.Error(exception, "The data kept for the deleted workstream {Workstream} could not be removed", cardKey);
            notice($"Deleted {cardKey}, but the data kept for it could not be removed: {exception.Message}");
        }
    }
}
