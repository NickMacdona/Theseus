using System.Text.RegularExpressions;
using System.Windows.Input;
using Theseus.Model.Projects;
using Theseus.Model.Questions;
using Theseus.Model.Waits;

namespace Theseus.App.ViewModels;

/// <summary>
/// One wait, as a question with its answers on its own row (1.6b, Nigel 2026-11-27: "I and my colleagues really have no
/// idea what is being asked here"): what is asked, why it matters, and a button per answer, labelled with its outcome.
/// </summary>
public sealed class WaitItemViewModel : ObservableObject
{
    private bool _isSearchHit;

    /// <summary>Creates the line.</summary>
    /// <param name="item">The wait.</param>
    /// <param name="question">Its question.</param>
    /// <param name="answers">Its answers that this view can carry out, in the question's order.</param>
    /// <param name="codes">For a session's question, which cards its codes name; null for the other waits.</param>
    /// <param name="links">For a session's question, where each code in it leads; null for the other waits.</param>
    internal WaitItemViewModel(WaitItem item, WaitQuestion question, IReadOnlyList<WaitAnswerViewModel> answers,
        QuestionCardCodes? codes = null, Func<string, (Action Follow, string ToolTip)?>? links = null)
    {
        Item = item;
        Question = question.Question;
        Why = question.Why;
        List<WaitAnswerViewModel> forwarded = [.. answers.Select(answer => answer with { Command = new ForwardCommand(answer.Command) })];
        Choices = [.. forwarded.Where(answer => !answer.IsOwnWords)];
        OwnWords = forwarded.FirstOrDefault(answer => answer.IsOwnWords);
        Answers = OwnWords is null ? Choices : [.. Choices, OwnWords];
        Codes = codes;
        Links = links;
    }

    /// <summary>The wait.</summary>
    public WaitItem Item { get; private set; }

    /// <summary>What is asked, in one sentence.</summary>
    public string Question { get; }

    /// <summary>What it holds up, and since when.</summary>
    public string Why { get; }

    /// <summary>Whether it says why.</summary>
    public bool HasWhy => Why.Length > 0;

    /// <summary>Its answers: its choices, then answering in his own words.</summary>
    public IReadOnlyList<WaitAnswerViewModel> Answers { get; }

    /// <summary>Its answers to choose from, each a button on the row.</summary>
    public IReadOnlyList<WaitAnswerViewModel> Choices { get; }

    /// <summary>Answering in his own words, a smaller link below the choices; null when it is not offered.</summary>
    public WaitAnswerViewModel? OwnWords { get; }

    /// <summary>Whether answering in his own words is offered.</summary>
    public bool HasOwnWords => OwnWords is not null;

    /// <summary>For a session's question, which cards its codes name; null for the other waits.</summary>
    public QuestionCardCodes? Codes { get; }

    /// <summary>
    /// For a session's question, where a code in it leads: only to a card of the asking card's project; null for the
    /// other waits, whose words link as the rest of the view's do.
    /// </summary>
    public Func<string, (Action Follow, string ToolTip)?>? Links { get; }

    /// <summary>For a session's question, the words that may be card codes; null for the other waits.</summary>
    public Regex? LinkTokens => Codes?.Tokens;

    /// <summary>Who asked it and in which project, for a session's question; empty for the other waits.</summary>
    public string AskedBy => Codes?.Asker.Line ?? string.Empty;

    /// <summary>Whether it says who asked.</summary>
    public bool HasAskedBy => AskedBy.Length > 0;

    /// <summary>The line in plain words: its question, for search and for the row's accessible name.</summary>
    public string Text => Question;

    /// <summary>Its first answer's words, or null when it has none.</summary>
    public string? Button => Answers.Count == 0 ? null : Answers[0].Label;

    /// <summary>Whether it has an answer: one without is never shown (1.6b).</summary>
    public bool HasButton => Answers.Count > 0;

    /// <summary>Its first answer.</summary>
    public ICommand? Command => Answers.Count == 0 ? null : Answers[0].Command;

    /// <summary>
    /// Whether the board's search found the card it concerns, which has no box to light, such as a scenario writer or a
    /// verifier.
    /// </summary>
    public bool IsSearchHit
    {
        get => _isSearchHit;
        set => Set(ref _isSearchHit, value);
    }

    internal string Face => string.Join("", new[] { Item.Kind.ToString(), Item.Text, Item.CardKey, Text, string.Join(",", Item.Pieces) }
        .Concat(Answers.Select(answer => $"{answer.Label}|{answer.Then}|{answer.IsOwnWords}")));

    /// <summary>Takes a new reading of the same line: what its answers act on, keeping its buttons on screen.</summary>
    internal void TakeOver(WaitItemViewModel fresh)
    {
        Item = fresh.Item;

        foreach ((WaitAnswerViewModel shown, WaitAnswerViewModel next) in Answers.Zip(fresh.Answers))
        {
            ((ForwardCommand)shown.Command).TakeInnerOf((ForwardCommand)next.Command);
        }
    }
}
