using Theseus.Model.Questions;

namespace Theseus.Model.Projects;

/// <summary>
/// A card waiting on the owner for an answer, as one wait: the question it asked, or only that its tab waits when it is
/// stopped at a prompt or nothing was recorded. The project view and Waiting for you both offer the answers of this wait.
/// </summary>
/// <param name="Key">The waiting card's key.</param>
/// <param name="Title">The waiting card's title.</param>
/// <param name="Prompt">The prompt its session is stopped at, or null.</param>
/// <param name="Question">The question it asked or is guessed to be asking, or null.</param>
public sealed record CardQuestionWait(string Key, string Title, PermissionPrompt? Prompt, OwnerQuestion? Question)
{
    /// <summary>The wait, with the question only when the board can answer it.</summary>
    public WaitItem Item => new(WaitKind.Answer,
        $"{QuestionWords.Named(Title, Prompt, Question)}; answer it {(Prompt is null && Question is not null ? "here or in its tab" : "in its tab")}.", [])
    {
        CardKey = Key,
        Subject = Title,
        Question = Prompt is null ? Question?.Text : null,
        Options = Prompt is null ? Question?.Options ?? [] : [],
        InTerminal = Prompt is not null || Question is null,
        Prompt = Prompt is { } stopped ? QuestionWords.Holding(stopped) : null,
        Since = Question?.AskedUtc,
    };
}
