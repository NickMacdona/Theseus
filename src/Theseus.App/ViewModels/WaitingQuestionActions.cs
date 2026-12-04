using System.Windows.Input;
using Theseus.Model.Projects;
using Theseus.Model.Questions;
using Theseus.Model.Waits;

namespace Theseus.App.ViewModels;

/// <summary>
/// What the Waiting for you tab's questions can do: the answers of the card's wait, as the project view offers them, a
/// guess cleared as not a question, and the card shown on the board.
/// </summary>
public sealed class WaitingQuestionActions
{
    private readonly Action<string, string?> _answer;
    private readonly Action<string> _goToTerminal;
    private readonly Action<string> _notAQuestion;
    private readonly Action<string> _showOnBoard;

    /// <summary>Acts on the questions through the shell.</summary>
    /// <param name="answer">Answers a card's question: with an option, or in the owner's own words when null.</param>
    /// <param name="goToTerminal">Brings a card's terminal forward.</param>
    /// <param name="notAQuestion">Clears a card's guessed question.</param>
    /// <param name="showOnBoard">Shows a card on the board.</param>
    public WaitingQuestionActions(Action<string, string?> answer, Action<string> goToTerminal, Action<string> notAQuestion, Action<string> showOnBoard)
    {
        _answer = answer;
        _goToTerminal = goToTerminal;
        _notAQuestion = notAQuestion;
        _showOnBoard = showOnBoard;
    }

    /// <summary>The row of a card with an open question.</summary>
    public WaitingQuestionRow Row(string key, string title, OwnerQuestion question, PermissionPrompt? prompt)
    {
        ArgumentNullException.ThrowIfNull(question);

        WaitQuestion? wait = WaitQuestions.For(new CardQuestionWait(key, title, prompt, question).Item);

        return new WaitingQuestionRow(key, title, prompt is null ? QuestionWords.Card(question) : QuestionWords.Card(prompt), question.AskedUtc,
            new Command(_ => _showOnBoard(key)))
        {
            Answers = [.. (wait?.Answers ?? []).Select(answer => Answer(key, answer)).OfType<WaitAnswerViewModel>()],
            IsGuess = question.IsGuess,
            NotAQuestion = question.IsGuess ? new Command(_ => _notAQuestion(key)) : null,
        };
    }

    private WaitAnswerViewModel? Answer(string key, WaitAnswer answer)
    {
        ICommand? command = answer.Action switch
        {
            WaitAnswerAction.Choose => new Command(_ => _answer(key, answer.Value)),
            WaitAnswerAction.OwnWords => new Command(_ => _answer(key, null)),
            WaitAnswerAction.GoToTerminal => new Command(_ => _goToTerminal(key)),
            _ => null,
        };

        return command is null ? null : new WaitAnswerViewModel(answer.Label, answer.Then, command, answer.Action == WaitAnswerAction.OwnWords);
    }
}
