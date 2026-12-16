using Theseus.Core.Domain;
using Theseus.Core.Proposals;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Proposals;

/// <summary>Reads the drawer card's proposals off the UI thread and shows them in its section.</summary>
internal sealed class ProposalsParticipant(ProposalService service, ProposalsSectionViewModel drawer) : IRefreshParticipant
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    public string Name => "proposals";

    public TimeSpan MinimumInterval => Interval;

    public async Task<Action<IBoardSurface>> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (drawer.CardKey is not { } card)
        {
            return _ => { };
        }

        ProposalsOfCard read = await ReadAsync(service, card, snapshot.Cards, cancellationToken).ConfigureAwait(false);

        return _ => drawer.Show(card, read);
    }

    /// <summary>A card's proposals and where it came from, with the proposer named as the board has it now.</summary>
    public static async Task<ProposalsOfCard> ReadAsync(
        ProposalService service, string cardKey, IReadOnlyList<Workstream>? cards, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(service);

        IReadOnlyList<ProposalView> proposals = await service.ListAsync(cardKey, cancellationToken).ConfigureAwait(false);

        if (await service.OriginAsync(cardKey, cancellationToken).ConfigureAwait(false) is not { } origin)
        {
            return new ProposalsOfCard(null, proposals);
        }

        IReadOnlyList<Workstream> known = cards ?? await service.CardsAsync(cancellationToken).ConfigureAwait(false);
        string? proposerNow = known.FirstOrDefault(card => string.Equals(card.Key, origin.ProposerKey, StringComparison.OrdinalIgnoreCase))?.Title;

        return new ProposalsOfCard(ProposalOriginView.From(origin, proposerNow), proposals);
    }
}
