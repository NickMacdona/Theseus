using Theseus.Core.Abstractions;
using Theseus.Core.Domain;
using Theseus.Core.Persistence;

namespace Theseus.Core.Mcp;

/// <summary>The issue keys a card shows, as a session's <c>start_work</c> adds to them.</summary>
public interface ICardIssues
{
    /// <summary>Adds the key to the card unless the card already shows it, in any letter case. Never removes one.</summary>
    /// <returns>Whether the card gained the key.</returns>
    /// <exception cref="InvalidOperationException">The card is not on the board, or the key could not be written.</exception>
    Task<bool> AddAsync(string cardKey, string issue, CancellationToken cancellationToken);
}

/// <summary>
/// Writes through <see cref="CardSidecars"/>, the path the owner's edits take, then has the card on show
/// take the key. Call off the UI thread: it reads and writes the board file.
/// </summary>
public sealed class BoardCardIssues : ICardIssues
{
    private readonly Func<IReadOnlyList<Workstream>> _cards;
    private readonly IBoardStore _board;
    private readonly Func<string, string, CancellationToken, Task> _show;
    private readonly Func<DateTimeOffset> _clock;

    /// <param name="cards">Every card as the board assembles it from disk, archived ones included.</param>
    /// <param name="show">Puts the key on the card on show, given the card key and the key; runs what it must on the UI thread.</param>
    public BoardCardIssues(
        Func<IReadOnlyList<Workstream>> cards,
        IBoardStore board,
        Func<string, string, CancellationToken, Task> show,
        Func<DateTimeOffset> clock)
    {
        _cards = cards;
        _board = board;
        _show = show;
        _clock = clock;
    }

    public async Task<bool> AddAsync(string cardKey, string issue, CancellationToken cancellationToken)
    {
        Workstream card = _cards().FirstOrDefault(known => string.Equals(known.Key, cardKey, StringComparison.OrdinalIgnoreCase))
                          ?? throw new InvalidOperationException($"The card {cardKey} is not on the board, so {issue} could not be added to it.");

        if (JiraKeySelection.Shows(card, issue))
        {
            return false;
        }

        try
        {
            CardSidecars.Save(_board, JiraKeySelection.Adding(card, issue), _clock());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"{issue} could not be written to the card {cardKey}: {exception.Message}", exception);
        }

        await _show(card.Key, issue, cancellationToken).ConfigureAwait(false);

        return true;
    }
}
