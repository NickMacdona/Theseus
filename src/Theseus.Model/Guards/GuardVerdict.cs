using System.Text.Json;

namespace Theseus.Model.Guards;

/// <summary>
/// What a PreToolUse guard decided, read from the hook's JSON <c>hookSpecificOutput.permissionDecision</c> (Nigel,
/// 2026-12-01). A reason may quote any word, so a word found in the output proves nothing. A guard that wrote no
/// decision decided nothing, and the call goes ahead.
/// </summary>
public sealed class GuardVerdict
{
    public const string Allow = "allow";

    public const string Ask = "ask";

    public const string Deny = "deny";

    /// <summary>Reads a guard's standard output.</summary>
    public GuardVerdict(string output) => (Decision, Reason) = Read(output);

    /// <summary>One of <see cref="Allow"/>, <see cref="Ask"/> or <see cref="Deny"/>.</summary>
    public string Decision { get; }

    /// <summary>The guard's reason, when it gave one.</summary>
    public string? Reason { get; }

    private static (string Decision, string? Reason) Read(string output)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(string.IsNullOrWhiteSpace(output) ? "{}" : output);

            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("hookSpecificOutput", out JsonElement specific)
                && specific.ValueKind == JsonValueKind.Object
                && specific.TryGetProperty("permissionDecision", out JsonElement decision)
                && decision.ValueKind == JsonValueKind.String
                && decision.GetString() is Ask or Deny)
            {
                string? reason = specific.TryGetProperty("permissionDecisionReason", out JsonElement said) && said.ValueKind == JsonValueKind.String
                    ? said.GetString()
                    : null;

                return (decision.GetString()!, reason);
            }
        }
        catch (JsonException)
        {
            // Output that is not the hook's JSON carries no decision.
        }

        return (Allow, null);
    }
}
