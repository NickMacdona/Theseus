using System.Windows.Threading;
using Theseus.App.ViewModels;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Domain;

namespace Theseus.App.Features;

/// <summary>
/// Makes a card and puts it on the board, for a feature that is not the new-card form. The plan file
/// is written by <see cref="ICardMaker"/> and the card is placed by <see cref="ShellViewModel.PlaceNew"/>,
/// the same two steps the form takes. Offered to features as a shared service.
/// </summary>
internal interface ICardCreator
{
    /// <summary>Makes the card and returns it as the board now has it, with its unique key.</summary>
    /// <exception cref="InvalidOperationException">The plan file was written and the card is not on the board.</exception>
    Task<Workstream> CreateAsync(NewCard card, string? stage, string? area, CancellationToken cancellationToken);
}

internal sealed class BoardCardCreator(ICardMaker maker, ShellViewModel shell, IPlanStore plans, Dispatcher ui) : ICardCreator
{
    public async Task<Workstream> CreateAsync(NewCard card, string? stage, string? area, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);

        string key = await Task.Run(() => maker.Make(card), cancellationToken).ConfigureAwait(false);

        return await ui.InvokeAsync(
            () => shell.PlaceNew(key, stage, area)?.Workstream
                  ?? throw new InvalidOperationException($"The card {key} was written to {plans.PathFor(key)} but is not on the board."),
            DispatcherPriority.Normal, cancellationToken);
    }
}
