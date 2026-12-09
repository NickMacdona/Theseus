namespace Theseus.Core.Notes;

/// <summary>Every card on the board, archived ones included, with the state of its live session.</summary>
public interface ICardDirectory
{
    Task<IReadOnlyList<NoteCard>> CardsAsync(CancellationToken cancellationToken);
}
