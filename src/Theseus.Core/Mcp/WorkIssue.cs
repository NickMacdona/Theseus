using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Theseus.Core.Attention;

namespace Theseus.Core.Mcp;

/// <summary>The issue key the work tools take, and the one a session last said it was on.</summary>
internal static partial class WorkIssue
{
    public const string Refusal = "issue must be an issue key, for example ABC-123.";

    public const string KeyDescription = "Issue key, for example ABC-123.";

    public static string? In(JsonObject arguments) => Normalised(McpToolContent.Text(arguments["issue"]));

    /// <summary>The key in the form the board keeps, or null when the text is not an issue key.</summary>
    public static string? Normalised(string? text) =>
        text?.Trim().ToUpperInvariant() is { } issue && Key().IsMatch(issue) ? issue : null;

    public static string? Current(WorkLog work, string sessionId) =>
        work.Read().LastOrDefault(mark => string.Equals(mark.SessionId, sessionId, StringComparison.OrdinalIgnoreCase)) is
        { Kind: WorkMarkKind.Start, Issue: { } issue }
            ? issue
            : null;

    [GeneratedRegex(@"^[A-Z][A-Z0-9]{1,9}-\d{1,6}$")]
    private static partial Regex Key();
}
