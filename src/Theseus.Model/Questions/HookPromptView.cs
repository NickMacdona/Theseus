namespace Theseus.Model.Questions;

/// <summary>The prompts as the hook changes them: each change is posted as a fact for the app to apply.</summary>
public sealed class HookPromptView : IPermissionPromptBook
{
    private readonly HookFactSink _sink;

    /// <summary>Over the inbox it posts to.</summary>
    public HookPromptView(HookFactSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        _sink = sink;
    }

    /// <inheritdoc />
    public void Write(PermissionPrompt prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        _sink.Post(prompt.SessionId, HookFactKind.PromptRecorded, prompt.Text);
    }

    /// <inheritdoc />
    public void Clear(string? sessionId) => _sink.Post(sessionId, HookFactKind.PromptCleared);
}
