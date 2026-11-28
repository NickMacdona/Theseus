using System.Windows.Input;
using Theseus.Core.Projects;
using Theseus.Core.Waits;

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
    internal WaitItemViewModel(WaitItem item, WaitQuestion question, IReadOnlyList<WaitAnswerViewModel> answers)
    {
        Item = item;
        Question = question.Question;
        Why = question.Why;
        Answers = answers;
    }

    /// <summary>The wait.</summary>
    public WaitItem Item { get; }

    /// <summary>What is asked, in one sentence.</summary>
    public string Question { get; }

    /// <summary>What it holds up, and since when.</summary>
    public string Why { get; }

    /// <summary>Whether it says why.</summary>
    public bool HasWhy => Why.Length > 0;

    /// <summary>Its answers, each a button on the row.</summary>
    public IReadOnlyList<WaitAnswerViewModel> Answers { get; }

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
    /// verifier (Nigel, 2026-11-26).
    /// </summary>
    public bool IsSearchHit
    {
        get => _isSearchHit;
        set => Set(ref _isSearchHit, value);
    }
}
