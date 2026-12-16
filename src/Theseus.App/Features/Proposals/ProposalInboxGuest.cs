using System.Collections.ObjectModel;
using Theseus.App.Features.Inbox;
using Theseus.Core.Domain;
using Theseus.Core.Inbox;
using Theseus.Core.Proposals;
using Theseus.Core.Refresh;

namespace Theseus.App.Features.Proposals;

/// <summary>Every waiting proposal as a row in the Inbox panel, counted in the proposing card's inbox badge.</summary>
public sealed class ProposalInboxGuest : IInboxGuest
{
    private readonly ProposalStore _store;
    private readonly IProposalOwner _owner;
    private readonly IRefreshRequests _refresh;
    private readonly Func<(IReadOnlyList<string> Stages, IReadOnlyList<string> Areas)> _cells;
    private readonly ProposalRowActions _actions;

    /// <param name="cells">The board's lanes and areas. Called on the UI thread.</param>
    /// <param name="notice">Puts a line in the board's notice strip. Called on the UI thread.</param>
    public ProposalInboxGuest(
        ProposalStore store,
        IProposalOwner owner,
        IRefreshRequests refresh,
        Func<(IReadOnlyList<string> Stages, IReadOnlyList<string> Areas)> cells,
        Action<string> openFile,
        Action<string> openCard,
        Action<string> notice)
    {
        _store = store;
        _owner = owner;
        _refresh = refresh;
        _cells = cells;
        _actions = new ProposalRowActions(openFile, openCard, notice, row => Rows.Remove(row));
    }

    public ObservableCollection<object> Rows { get; } = [];

    public async Task<InboxGuestRead> GatherAsync(BoardSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        IReadOnlyList<Proposal> waiting = await _store.WaitingAsync(cancellationToken).ConfigureAwait(false);
        Dictionary<string, Workstream> cards = new(StringComparer.OrdinalIgnoreCase);

        foreach (Workstream card in snapshot.Cards)
        {
            cards.TryAdd(card.Key, card);
        }

        IReadOnlyList<WaitingItem> items = [.. waiting.Select(proposal => WaitingItem.ForProposal(
            proposal.CardKey, proposal.Id, proposal.CreatedUtc,
            cards.GetValueOrDefault(proposal.CardKey)?.Title ?? proposal.CardKey, proposal.Title))];

        return new InboxGuestRead(items, () => Show(waiting, cards, snapshot.NowUtc));
    }

    private void Show(IReadOnlyList<Proposal> waiting, Dictionary<string, Workstream> cards, DateTimeOffset nowUtc)
    {
        (IReadOnlyList<string> stages, IReadOnlyList<string> areas) = _cells();
        List<object> wanted = [];

        foreach (Proposal proposal in waiting)
        {
            ProposalRowViewModel row = Rows.OfType<ProposalRowViewModel>().FirstOrDefault(known =>
                                           known.Id == proposal.Id && string.Equals(known.CardKey, proposal.CardKey, StringComparison.OrdinalIgnoreCase))
                                       ?? new ProposalRowViewModel(proposal, _owner, _refresh, _actions);
            Workstream? card = cards.GetValueOrDefault(proposal.CardKey);

            row.Update(proposal, card?.Title ?? proposal.CardKey, card?.Column, card?.Area, stages, areas, nowUtc);
            wanted.Add(row);
        }

        InPlace.Update(Rows, wanted);
    }
}
