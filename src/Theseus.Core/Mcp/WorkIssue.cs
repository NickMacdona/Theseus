using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Theseus.Core.Attention;

namespace Theseus.Core.Mcp;

/// <summary>The issue key the work tools take, and the one a session last said it was on.</summary>
internal static partial class WorkIssue
{
    public const string Refusal = "issue must be a Jira key, for example NDC-680.";

    public const string KeyDescription = "Jira issue key, for example NDC-680.";

    public static string? In(JsonObject arguments) =>
        McpToolContent.Text(arguments["issue"])?.Trim().ToUpperInvariant() is { } issue && Key().IsMatch(issue)
            ? issue
            : null;

    public static string? Current(WorkLog work, string sessionId) =>
        work.Read().LastOrDefault(mark => string.Equals(mark.SessionId, sessionId, StringComparison.OrdinalIgnoreCase)) is
        { Kind: WorkMarkKind.Start, Issue: { } issue }
            ? issue
            : null;

    [GeneratedRegex(@"^[A-Z][A-Z0-9]{1,9}-\d{1,6}$")]
    private static partial Regex Key();
}
