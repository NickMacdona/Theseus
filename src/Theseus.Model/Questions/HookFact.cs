using Theseus.Contracts;

namespace Theseus.Model.Questions;

/// <summary>
/// One thing the hook saw, posted to the app's inbox and never changed. The app is the only writer of question and
/// prompt state: it applies each fact in the order posted, then removes it.
/// </summary>
/// <param name="SessionId">The session it happened in.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Text">The guessed question or the prompt, for the kinds that carry one.</param>
/// <param name="AtUtc">When the hook saw it.</param>
public sealed record HookFact(string SessionId, HookFactKind Kind, string? Text, DateTimeOffset AtUtc)
{
    /// <summary>The exchange format it was written in.</summary>
    public int FormatVersion { get; init; } = ExchangeFormat.Current;

    /// <summary>Whether it is about the session's question rather than its prompt.</summary>
    public bool IsAboutQuestion => Kind is not (HookFactKind.PromptRecorded or HookFactKind.PromptCleared);

    /// <summary>The session's question once this fact is applied to it.</summary>
    public OwnerQuestion? AppliedTo(OwnerQuestion? question) => Kind switch
    {
        HookFactKind.QuestionCleared => null,
        HookFactKind.AnsweredQuestionCleared => question is { IsOpen: false } ? null : question,
        HookFactKind.QuestionGuessed when question is { IsGuess: false } => question,
        HookFactKind.QuestionGuessed => new OwnerQuestion(SessionId, Text ?? string.Empty, IsGuess: true, AtUtc),
        HookFactKind.GuessCleared => question is { IsGuess: true } ? null : question,
        _ => question,
    };

    /// <summary>The session's prompt once this fact is applied to it.</summary>
    public PermissionPrompt? AppliedTo(PermissionPrompt? prompt) => Kind switch
    {
        HookFactKind.PromptRecorded => new PermissionPrompt(SessionId, Text ?? string.Empty, AtUtc),
        HookFactKind.PromptCleared => null,
        _ => prompt,
    };
}
