using System.Text.Json.Nodes;
using Theseus.Core.Mcp;
using Theseus.Tests.Views;

namespace Theseus.Tests.Features;

/// <summary>start_work as the board module wires it: called off the UI thread, shown on the card on the board.</summary>
[TestFixture]
public class StartWorkBoardTests
{
    [Test]
    public async Task StartWork_FromTheToolServerThread_PutsTheKeyOnTheCardOnShow()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture().WithCard("sample-card", "Sample card"));
        WpfHost.Run(() =>
        {
            fixture.Run();
            fixture.Shell.Refresh();
        });
        IMcpTool tool = fixture.Registry.Contributions<IMcpTool>().Single(candidate => candidate.Name == StartWorkTool.ToolName);

        JsonObject result = await Task.Run(() => tool.CallAsync(
            new McpSession("session-1", "sample-card", "Sample card"), new JsonObject { ["issue"] = "ABC-123" }, CancellationToken.None));

        IReadOnlyList<string> shown = WpfHost.Run(() => fixture.Board.Card("sample-card")!.JiraKeys);
        Assert.Multiple(() =>
        {
            Assert.That(result["isError"]!.GetValue<bool>(), Is.False);
            Assert.That(shown, Is.EqualTo(new[] { "ABC-123" }));
        });
    }
}
