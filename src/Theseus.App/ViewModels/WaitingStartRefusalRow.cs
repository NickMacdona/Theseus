using System.Windows.Input;

namespace Theseus.App.ViewModels;

/// <summary>A card whose start was refused, on the Waiting for you tab, with why and what corrects it.</summary>
/// <param name="Key">The card's key.</param>
/// <param name="Title">The card's title.</param>
/// <param name="Reason">Why it did not start, as the start said it.</param>
/// <param name="Dismiss">Takes the row away.</param>
public sealed record WaitingStartRefusalRow(string Key, string Title, string Reason, ICommand Dismiss)
{
    /// <summary>Opens the project.md whose row it starts from, where its repos and branch are corrected; null for a card in no project.</summary>
    public ICommand? OpenProjectFile { get; init; }

    /// <summary>Whether it starts from a project's row, so Open project.md is offered.</summary>
    public bool HasProjectFile => OpenProjectFile is not null;

    /// <summary>Starts the card again, once what refused it is corrected.</summary>
    public ICommand? StartAgain { get; init; }

    /// <summary>Selects the card on the board.</summary>
    public ICommand? Show { get; init; }
}
