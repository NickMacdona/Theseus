using System.Text.Json.Nodes;
using Theseus.Model.Attention;
using Theseus.Model.Mcp;

namespace Theseus.Tests.Mcp;

/// <summary>Claude Code shows a session only the first 4,096 characters of a server's instructions, so all of Theseus's must fit.</summary>
[TestFixture]
public class McpInstructionsLengthTests
{
    private const int PropertyLimit = 200;

    [TestCase(false)]
    [TestCase(true)]
    public void TheInstructions_FitWithinWhatClaudeCodeShows_AttendedOrUnattended(bool unattended)
    {
        Assert.That(McpHandler.InstructionsFor(unattended).Length, Is.LessThan(McpHandler.InstructionsLimit));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TheInstructions_EndWithTheirLastSentence_AttendedOrUnattended(bool unattended)
    {
        Assert.That(McpHandler.InstructionsFor(unattended), Does.EndWith(McpHandler.LastSentence));
    }

    [TestCase("report_back", "document")]
    [TestCase("propose_workstream", "brief")]
    public void TheToolPropertyThatCarriesTheDiagramRule_AsksForDiagrams_InUnder200Characters(string tool, string property)
    {
        string description = PropertyDescription(tool, property);

        Assert.Multiple(() =>
        {
            Assert.That(description, Does.Contain("Mermaid diagrams").And.Contain("main flow").And.Contain("key interaction"));
            Assert.That(description.Length, Is.LessThan(PropertyLimit));
        });
    }

    private static string PropertyDescription(string tool, string property)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"theseus-mcp-{Guid.NewGuid():N}");
        McpHandler handler = new McpHandler(
            new WorkLog(Path.Combine(directory, "work.jsonl")),
            () => new List<AttentionInterval>(),
            sessionId => new McpSession(sessionId, "ledger-mcp", "LEDGER MCP"),
            () => new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero),
            TimeZoneInfo.Utc);
        JsonObject message = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = "tools/list" };

        JsonNode tools = JsonNode.Parse(handler.Handle("session-1", message.ToJsonString(), null).Body!)!["result"]!["tools"]!;
        JsonNode found = tools.AsArray().Single(each => each!["name"]!.GetValue<string>() == tool)!;

        return found["inputSchema"]!["properties"]![property]!["description"]!.GetValue<string>();
    }
}
