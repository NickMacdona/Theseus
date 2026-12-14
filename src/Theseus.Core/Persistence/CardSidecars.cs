using Theseus.Core.Abstractions;
using Theseus.Core.Domain;

namespace Theseus.Core.Persistence;

/// <summary>
/// The one writer of a card's own entry in the board file, for the owner's edits and a session's
/// <c>start_work</c> alike. Reads the file, replaces or adds the card's entry and writes the whole file
/// back atomically, so a writer between that read and write loses to this one.
/// </summary>
public static class CardSidecars
{
    public static void Save(IBoardStore board, Workstream card, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(card);

        List<WorkstreamSidecar> sidecars = [.. board.Read()];
        int index = sidecars.FindIndex(sidecar => string.Equals(sidecar.Key, card.Key, StringComparison.OrdinalIgnoreCase));

        WorkstreamSidecar updated = index >= 0
            ? sidecars[index] with
              {
                  Column = card.Column,
                  IsBlocked = card.IsBlocked,
                  ReopenTomorrow = card.ReopenTomorrow,
                  JiraKeys = card.JiraKeys,
                  RemovedJiraKeys = card.RemovedJiraKeys,
                  WindowGroup = card.WindowGroup,
                  Area = card.Area,
                  StatusDocumentPath = card.StatusDocumentPath,
                  LastSessionId = card.LastSessionId,
                  EveryStartPrompt = card.EveryStartPrompt,
                  UpdatedUtc = now,
              }
            : new WorkstreamSidecar(card.Key, card.Column, card.IsBlocked, IsArchived: false,
                ColorIsManual: true, card.ReopenTomorrow, card.JiraKeys,
                card.StatusDocumentPath, card.LastSessionId, now, now)
              {
                  RemovedJiraKeys = card.RemovedJiraKeys,
                  WindowGroup = card.WindowGroup,
                  Area = card.Area,
                  EveryStartPrompt = card.EveryStartPrompt,
              };

        if (index >= 0)
        {
            sidecars[index] = updated;
        }
        else
        {
            sidecars.Add(updated);
        }

        board.Write(sidecars);
    }
}
