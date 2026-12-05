namespace Theseus.Model.Questions;

/// <summary>
/// The questions as the hook sees them: the app's record with the facts still waiting in the inbox applied over it. Every
/// change is posted as a fact; the hook never writes the app's record.
/// </summary>
public sealed class HookQuestionView : IOwnerQuestionBook
{
    private readonly OwnerQuestionStore _record;
    private readonly HookFactSink _sink;

    /// <summary>Over the app's record, which it only reads, and the inbox it posts to.</summary>
    public HookQuestionView(OwnerQuestionStore record, HookFactSink sink)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(sink);
        _record = record;
        _sink = sink;
    }

    /// <inheritdoc />
    public OwnerQuestion? Read(string? sessionId)
    {
        // Facts before the record: one the app applies in between is then applied twice, which changes nothing, rather
        // than missed.
        IReadOnlyList<(HookFact Fact, Action Remove)> waiting = _sink.Inbox.Waiting(sessionId);
        OwnerQuestion? question = _record.Read(sessionId);

        foreach ((HookFact fact, Action _) in waiting)
        {
            if (fact.IsAboutQuestion)
            {
                question = fact.AppliedTo(question);
            }
        }

        return question;
    }

    /// <inheritdoc />
    public void Guess(OwnerQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);
        _sink.Post(question.SessionId, HookFactKind.QuestionGuessed, question.Text);
    }

    /// <inheritdoc />
    public void Clear(string? sessionId) => _sink.Post(sessionId, HookFactKind.QuestionCleared);

    /// <inheritdoc />
    public void ClearAnswered(string? sessionId) => _sink.Post(sessionId, HookFactKind.AnsweredQuestionCleared);

    /// <inheritdoc />
    public void ClearGuess(string? sessionId) => _sink.Post(sessionId, HookFactKind.GuessCleared);
}
