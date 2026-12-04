using System.Windows.Input;

namespace Theseus.App.ViewModels;

/// <summary>A question a session has asked the owner, on the Waiting for you tab.</summary>
/// <param name="Key">The asking card's key.</param>
/// <param name="Title">The asking card's title.</param>
/// <param name="Text">The question, saying when it is only a guess.</param>
/// <param name="AskedUtc">When it was asked.</param>
/// <param name="Show">Shows the card on the board.</param>
public sealed record WaitingQuestionRow(string Key, string Title, string Text, DateTimeOffset AskedUtc, ICommand? Show)
{
    /// <summary>The answers the project view gives the same question, one button each.</summary>
    public IReadOnlyList<WaitAnswerViewModel> Answers { get; init; } = [];

    /// <summary>The answers drawn as buttons: all but answering in his own words.</summary>
    public IReadOnlyList<WaitAnswerViewModel> Choices => [.. Answers.Where(answer => !answer.IsOwnWords)];

    /// <summary>Answering in his own words, drawn as a smaller link under the choices; null when not offered.</summary>
    public WaitAnswerViewModel? OwnWords => Answers.FirstOrDefault(answer => answer.IsOwnWords);

    /// <summary>The own-words link's label, empty when it is not offered.</summary>
    public string OwnWordsLabel => OwnWords?.Label ?? string.Empty;

    /// <summary>Whether the question was guessed from the end of a turn rather than asked.</summary>
    public bool IsGuess { get; init; }

    /// <summary>Clears a guess that is not a question; null for a question asked outright.</summary>
    public ICommand? NotAQuestion { get; init; }

    /// <summary>What the row shows, so a refresh that changes none of it keeps the row and its focus.</summary>
    public string Shape => string.Join("|", [Key, Text, AskedUtc.ToString("O"), IsGuess.ToString(), .. Answers.Select(answer => answer.Label)]);
}
