namespace Theseus.Model.Questions;

/// <summary>What the hook saw happen in a session.</summary>
public enum HookFactKind
{
    /// <summary>The owner answered whatever the session had open.</summary>
    QuestionCleared,

    /// <summary>An answer given on the board was delivered, so a question answered there is done.</summary>
    AnsweredQuestionCleared,

    /// <summary>A turn ended asking in prose; <see cref="HookFact.Text"/> is the line.</summary>
    QuestionGuessed,

    /// <summary>A turn ended without asking, so a guess no longer stands.</summary>
    GuessCleared,

    /// <summary>The session stopped at a prompt; <see cref="HookFact.Text"/> is what it said.</summary>
    PromptRecorded,

    /// <summary>The owner typed or the turn ended, so the prompt was answered.</summary>
    PromptCleared,
}
