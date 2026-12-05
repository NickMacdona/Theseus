namespace Theseus.Model.Questions;

/// <summary>The prompt a session is stopped at, as the hook records and clears it.</summary>
public interface IPermissionPromptBook
{
    /// <summary>Records the prompt, replacing any earlier one.</summary>
    void Write(PermissionPrompt prompt);

    /// <summary>Clears the session's prompt.</summary>
    void Clear(string? sessionId);
}
