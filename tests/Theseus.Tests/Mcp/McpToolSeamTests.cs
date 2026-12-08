using System.Text.Json.Nodes;
using Theseus.Core.Mcp;

namespace Theseus.Tests.Mcp;

[TestFixture]
public class McpToolSeamTests
{
    private static readonly McpSession Known = new("session-1", "card-one", "Card one");

    [Test]
    public async Task ToolsList_OffersEveryRegisteredToolInRegistrationOrder()
    {
        McpHandler handler = Handler(new EchoTool("second_tool"), new EchoTool("first_tool"));

        JsonArray tools = (await Request(handler, "tools/list", null))["result"]!["tools"]!.AsArray();

        Assert.That(tools.Select(tool => tool!["name"]!.GetValue<string>()),
            Is.EqualTo(new[] { "second_tool", "first_tool" }));
        Assert.That(handler.ToolNames, Is.EqualTo(new[] { "second_tool", "first_tool" }));
    }

    [Test]
    public async Task ToolsCall_RoutesToTheToolNamedWithTheSessionAndArguments()
    {
        McpHandler handler = Handler(new EchoTool("other"), new EchoTool("echo"));

        JsonNode result = await Call(handler, "echo", new JsonObject { ["word"] = "hello" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.False);
        Assert.That(Text(result), Is.EqualTo("echo card-one hello"));
    }

    [Test]
    public async Task ToolsCall_AnswersInvalidParamsForAToolThatIsNotRegistered()
    {
        McpHandler handler = Handler(new EchoTool("echo"));

        JsonNode response = await Request(handler, "tools/call",
            new JsonObject { ["name"] = "start_work", ["arguments"] = new JsonObject() });

        Assert.That(response["error"]!["code"]!.GetValue<int>(), Is.EqualTo(-32602));
        Assert.That(response["error"]!["message"]!.GetValue<string>(), Is.EqualTo("Unknown tool: start_work"));
    }

    [Test]
    public async Task ToolsCall_AnswersInvalidParamsWhenNoToolIsNamed()
    {
        JsonNode response = await Request(Handler(new EchoTool("echo")), "tools/call", new JsonObject());

        Assert.That(response["error"]!["code"]!.GetValue<int>(), Is.EqualTo(-32602));
    }

    [Test]
    public async Task ToolsCall_ReturnsAToolThatThrowsAsAnErrorResultNamingIt()
    {
        McpHandler handler = Handler(new ThrowingTool());

        JsonNode result = await Call(handler, "breaks", new JsonObject());

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Is.EqualTo("breaks failed: the store is unavailable"));
    }

    [Test]
    public async Task ToolsCall_StillServesOtherToolsAfterOneHasThrown()
    {
        McpHandler handler = Handler(new ThrowingTool(), new EchoTool("echo"));
        await Call(handler, "breaks", new JsonObject());

        JsonNode result = await Call(handler, "echo", new JsonObject { ["word"] = "after" });

        Assert.That(Text(result), Is.EqualTo("echo card-one after"));
    }

    [Test]
    public void ToolsCall_LetsCancellationThrough()
    {
        McpHandler handler = Handler(new CancelledTool());

        Assert.That(async () => await Call(handler, "cancelled", new JsonObject()),
            Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public void Constructor_ThrowsNamingBothToolsWhenTwoShareAName()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(
            () => _ = Handler(new EchoTool("echo"), new ThrowingTool(), new EchoTool("echo")))!;

        Assert.That(thrown.Message, Does.Contain("'echo'").And.Contain(nameof(EchoTool)));
    }

    [Test]
    public void Constructor_ThrowsWhenAToolHasNoName()
    {
        Assert.Throws<ArgumentException>(() => _ = Handler(new EchoTool(" ")));
    }

    [Test]
    public void WorkTimeTools_NamesMatchTheToolsItCreates()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"theseus-mcp-seam-{Guid.NewGuid():N}");

        IReadOnlyList<IMcpTool> tools = WorkTimeTools.Create(
            new Theseus.Core.Attention.WorkLog(Path.Combine(directory, "work.jsonl")), () => [], () => DateTimeOffset.UnixEpoch);

        Assert.That(tools.Select(tool => tool.Name), Is.EqualTo(WorkTimeTools.Names));
        Assert.That(tools.Select(tool => tool.Descriptor["name"]!.GetValue<string>()), Is.EqualTo(WorkTimeTools.Names));
    }

    [Test]
    public void AllowedToolsFor_NamesEachRegisteredToolUnderTheServerWithNoWildcard()
    {
        McpHandler handler = Handler(new EchoTool("echo"), new EchoTool("send_note"));

        string allowed = TheseusMcp.AllowedToolsFor(handler.ToolNames);

        Assert.That(allowed, Is.EqualTo("mcp__theseus__echo,mcp__theseus__send_note"));
    }

    [Test]
    public void UseTools_MakesAllowedToolsFollowTheRegisteredSet()
    {
        IReadOnlyList<string> before = TheseusMcp.ToolNames;

        try
        {
            TheseusMcp.UseTools(["start_work", "send_note"]);

            Assert.That(TheseusMcp.AllowedTools, Is.EqualTo("mcp__theseus__start_work,mcp__theseus__send_note"));
        }
        finally
        {
            TheseusMcp.UseTools(before);
        }
    }

    private static McpHandler Handler(params IMcpTool[] tools) =>
        new(tools, sessionId => sessionId == Known.SessionId ? Known : null);

    private static async Task<JsonNode> Request(McpHandler handler, string method, JsonObject? parameters)
    {
        JsonObject message = new() { ["jsonrpc"] = "2.0", ["id"] = 7, ["method"] = method };

        if (parameters is not null)
        {
            message["params"] = parameters;
        }

        McpResponse response = await handler.HandleAsync(Known.SessionId, message.ToJsonString(), null, CancellationToken.None);

        Assert.That(response.StatusCode, Is.EqualTo(200));

        return JsonNode.Parse(response.Body!)!;
    }

    private static async Task<JsonNode> Call(McpHandler handler, string tool, JsonObject arguments) =>
        (await Request(handler, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments }))["result"]!;

    private static string Text(JsonNode result) => result["content"]![0]!["text"]!.GetValue<string>();

    private sealed class EchoTool(string name) : IMcpTool
    {
        public string Name => name;

        public JsonObject Descriptor => McpToolContent.Descriptor(name, "Says a word back.",
            new JsonObject { ["word"] = McpToolContent.Property("The word.") });

        public Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken) =>
            Task.FromResult(McpToolContent.Result(
                $"{name} {session.WorkstreamKey} {McpToolContent.Text(arguments["word"])}"));
    }

    private sealed class ThrowingTool : IMcpTool
    {
        public string Name => "breaks";

        public JsonObject Descriptor => McpToolContent.Descriptor(Name, "Always fails.", new JsonObject());

        public Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("the store is unavailable");
    }

    private sealed class CancelledTool : IMcpTool
    {
        public string Name => "cancelled";

        public JsonObject Descriptor => McpToolContent.Descriptor(Name, "Never finishes.", new JsonObject());

        public Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken) =>
            Task.FromCanceled<JsonObject>(new CancellationToken(canceled: true));
    }
}
