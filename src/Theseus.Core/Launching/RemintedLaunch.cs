namespace Theseus.Core.Launching;

/// <summary>The launch a failed resume is retried as: a first run under a new identifier.</summary>
public static class RemintedLaunch
{
    public static LaunchSpec For(LaunchSpec spec, string newSessionId)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentException.ThrowIfNullOrWhiteSpace(newSessionId);

        return spec with
        {
            SessionId = newSessionId,
            Mode = LaunchMode.FirstRun,
            Prompt = spec.PromptIfReminted ?? spec.Prompt,
            PromptIfReminted = null,

            // The tool server knows a session by the identifier in its URL, so a configuration left
            // naming the abandoned identifier connects the new session as a session that does not exist.
            McpConfig = spec.McpConfig?.Replace(spec.SessionId, newSessionId, StringComparison.OrdinalIgnoreCase),
        };
    }
}
