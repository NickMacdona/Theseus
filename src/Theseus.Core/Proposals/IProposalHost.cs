using Theseus.Core.Domain;

namespace Theseus.Core.Proposals;

/// <summary>The card an approved proposal becomes: the proposer's directories, the owner's choice of cell.</summary>
public sealed record ProposedCard(
    string Title,
    string Opening,
    string WorkingDirectory,
    IReadOnlyList<string> AddDirectories,
    string? Stage,
    string? Area,
    string? Issue);

/// <summary>
/// The board's side of an approval: making the card the way the board makes every card, linking
/// through the links feature and starting through the board's own start and the lineage fork. Each
/// step after the card is made answers with what went wrong, or null.
/// </summary>
public interface IProposalHost
{
    /// <summary>Makes the card and returns it as the board now has it, with its unique key.</summary>
    /// <exception cref="IOException">The card's file could not be written.</exception>
    /// <exception cref="InvalidOperationException">The card was written and is not on the board.</exception>
    Task<Workstream> CreateCardAsync(ProposedCard card, CancellationToken cancellationToken);

    /// <summary>Links the proposer as blocked by the made card.</summary>
    Task<string?> LinkAsync(Proposal proposal, Workstream proposer, Workstream made, CancellationToken cancellationToken);

    /// <summary>Starts the made card's first session, the way Start on the card does.</summary>
    Task<string?> StartFreshAsync(Workstream made, CancellationToken cancellationToken);

    /// <summary>Starts the made card as a fork of the proposer's session, opening with <paramref name="opening"/> as given.</summary>
    Task<string?> StartForkAsync(Workstream proposer, Workstream made, string opening, CancellationToken cancellationToken);
}
