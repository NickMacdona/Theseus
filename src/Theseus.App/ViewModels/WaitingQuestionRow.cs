using System.Windows.Input;

namespace Theseus.App.ViewModels;

/// <summary>A question a session has asked the owner, on the Waiting for you tab.</summary>
/// <param name="Key">The asking card's key.</param>
/// <param name="Title">The asking card's title.</param>
/// <param name="Text">The question.</param>
/// <param name="AskedUtc">When it was asked.</param>
/// <param name="Show">Opens the card, where the question is answered.</param>
public sealed record WaitingQuestionRow(string Key, string Title, string Text, DateTimeOffset AskedUtc, ICommand? Show);
