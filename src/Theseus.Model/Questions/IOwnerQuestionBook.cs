namespace Theseus.Model.Questions;

/// <summary>A session's open question as the hook reads and changes it.</summary>
public interface IOwnerQuestionBook
{
    /// <summary>The session's open question, or null.</summary>
    OwnerQuestion? Read(string? sessionId);

    /// <summary>Records a guess, unless the session has a question of its own open.</summary>
    void Guess(OwnerQuestion question);

    /// <summary>Clears whatever the session had open.</summary>
    void Clear(string? sessionId);

    /// <summary>Clears the session's question only if it was answered on the board.</summary>
    void ClearAnswered(string? sessionId);

    /// <summary>Clears a guess and leaves an asked question.</summary>
    void ClearGuess(string? sessionId);
}
