using System.Windows.Threading;
using Theseus.App.ViewModels;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Lineage;
using Theseus.Core.Links;
using Theseus.Core.Proposals;

namespace Theseus.App.Features.Proposals;

/// <summary>
/// An approval's side of the board. The card is made by the shared card creator, the link by the
/// links feature, a fresh start by the card's own Start and a fork by the lineage split service:
/// nothing here is a second way of doing any of them.
/// </summary>
internal sealed class BoardProposalHost(
    ICardCreator cards,
    LinkBook links,
    SplitService split,
    ShellViewModel shell,
    BoardViewModel board,
    Dispatcher ui) : IProposalHost
{
    public Task<Workstream> CreateCardAsync(ProposedCard card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);

        return cards.CreateAsync(
            new NewCard(card.Title, card.WorkingDirectory, card.AddDirectories, card.Opening) { Issues = card.Issue is { } issue ? [issue] : [] },
            card.Stage, card.Area, cancellationToken);
    }

    public async Task<string?> LinkAsync(Proposal proposal, Workstream proposer, Workstream made, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        ArgumentNullException.ThrowIfNull(proposer);
        ArgumentNullException.ThrowIfNull(made);

        LinkOutcome outcome = await links.LinkAsync(new LinkRequest(proposer.Key, proposer.Title, LinkBlocker.Card(made.Key, made.Title),
            $"Proposal {proposal.Id} asked to wait for the card it became.", proposal.SessionId), cancellationToken).ConfigureAwait(false);

        return outcome.Refusal;
    }

    public async Task<string?> StartFreshAsync(Workstream made, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(made);

        Task? preparation = await ui.InvokeAsync(() =>
        {
            if (board.Card(made.Key) is not { } card)
            {
                return null;
            }

            shell.StartCardCommand.Execute(card);

            return shell.Preparation;
        }, DispatcherPriority.Normal, cancellationToken);

        if (preparation is null)
        {
            return "It is no longer on the board, so it was not started.";
        }

        await preparation.WaitAsync(cancellationToken).ConfigureAwait(false);

        return await ui.InvokeAsync(
            () => string.IsNullOrWhiteSpace(board.Card(made.Key)?.Workstream.LastSessionId) ? $"It was not started. {shell.Notice}".TrimEnd() : null,
            DispatcherPriority.Normal, cancellationToken);
    }

    public async Task<string?> StartForkAsync(Workstream proposer, Workstream made, string opening, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(proposer);
        ArgumentNullException.ThrowIfNull(made);

        SplitChildOutcome outcome = await split.ForkCardAsync(proposer.Key, made, opening, cancellationToken).ConfigureAwait(false);

        return outcome.State switch
        {
            ForkState.Started => null,
            ForkState.Failed => $"Its fork of \"{proposer.Title}\" was not started. {outcome.Detail}",
            _ => outcome.Detail,
        };
    }
}
