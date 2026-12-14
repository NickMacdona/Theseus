using System.Text.Json.Nodes;
using Theseus.Core.Abstractions;
using Theseus.Core.Attention;
using Theseus.Core.Domain;
using Theseus.Core.Mcp;
using Theseus.Core.Persistence;

namespace Theseus.Tests.Mcp;

/// <summary>A session's start_work puts the issue on its card, through the writer the owner's edits use.</summary>
[TestFixture]
public class StartWorkCardTests
{
    private const string CardKey = "sample-card";

    private static readonly DateTimeOffset Nine = new(2026, 9, 17, 9, 0, 0, TimeSpan.Zero);

    private string _directory = string.Empty;
    private PlanStore _plans = null!;
    private CountingBoardStore _board = null!;
    private WorkLog _work = null!;
    private CountingRefreshRequests _refresh = null!;
    private List<(string Card, string Issue)> _shown = [];
    private IReadOnlyList<IMcpTool> _tools = [];

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-start-work-card-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _plans = new PlanStore(Path.Combine(_directory, "workstreams"));
        _board = new CountingBoardStore(new BoardStore(Path.Combine(_directory, "board.json")));
        _work = new WorkLog(Path.Combine(_directory, "work.jsonl"));
        _refresh = new CountingRefreshRequests();
        _shown = [];

        _plans.Write(CardKey, new SessionPlan(1, "Sample card", "#208DD7", _directory, [], null, "2026-09-17T09:00:00", "Begin with ABC-1.")
        {
            JiraKeys = ["DEF-2"],
        });

        BoardCardIssues issues = new(Cards, _board, Show, () => Nine);

        _tools = WorkTimeTools.Create(_work, _ => null, _plans.PathFor, () => [], issues, _refresh, () => Nine, TimeZoneInfo.Utc);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Test]
    public async Task StartWork_AddsANewKeyToTheCard()
    {
        await StartWork("GHI-3");

        Assert.That(CardKeys(), Is.EqualTo(new[] { "ABC-1", "DEF-2", "GHI-3" }));
    }

    [Test]
    public async Task StartWork_AsksForARefreshWhenTheCardGainsAKey()
    {
        await StartWork("GHI-3");

        Assert.That(_refresh.Reasons, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task StartWork_ShowsANewKeyOnTheCardOnShow()
    {
        await StartWork("GHI-3");

        Assert.That(_shown, Is.EqualTo(new[] { (CardKey, "GHI-3") }));
    }

    [Test]
    public async Task StartWork_WritesTheMarkWhenTheCardGainsAKey()
    {
        await StartWork("GHI-3");

        Assert.That(_work.Read().Select(mark => (mark.Kind, mark.Issue)), Is.EqualTo(new[] { (WorkMarkKind.Start, (string?)"GHI-3") }));
    }

    [Test]
    public async Task StartWork_SaysTheCardGainedTheKey()
    {
        JsonObject result = await StartWork("GHI-3");

        Assert.That(result[StartWorkTool.AddedToCard]!.GetValue<bool>(), Is.True);
    }

    [TestCase("DEF-2", TestName = "StartWork_WritesNothingForAKeyThePlanListHas")]
    [TestCase("ABC-1", TestName = "StartWork_WritesNothingForAKeyThePromptNames")]
    [TestCase("def-2", TestName = "StartWork_WritesNothingForAKeyTheCardShowsInAnotherCase")]
    public async Task StartWork_WritesNothingForAKeyTheCardShows(string issue)
    {
        await StartWork(issue);

        Assert.Multiple(() =>
        {
            Assert.That(_board.Writes, Is.Zero);
            Assert.That(_refresh.Reasons, Is.Empty);
            Assert.That(_shown, Is.Empty);
        });
    }

    [Test]
    public async Task StartWork_SaysTheCardDidNotGainAKeyItShows()
    {
        JsonObject result = await StartWork("DEF-2");

        Assert.That(result[StartWorkTool.AddedToCard]!.GetValue<bool>(), Is.False);
    }

    [Test]
    public async Task StartWork_WritesTheMarkForAKeyTheCardShows()
    {
        await StartWork("DEF-2");

        Assert.That(_work.Read().Select(mark => mark.Issue), Is.EqualTo(new[] { "DEF-2" }));
    }

    [Test]
    public async Task StartWork_ASecondKeyLeavesTheFirstOnTheCard()
    {
        await StartWork("GHI-3");
        await StartWork("JKL-4");

        Assert.That(CardKeys(), Is.EqualTo(new[] { "ABC-1", "DEF-2", "GHI-3", "JKL-4" }));
    }

    [Test]
    public async Task StopWork_LeavesTheKeyOnTheCard()
    {
        await StartWork("GHI-3");

        await Tool(StopWorkTool.ToolName).CallAsync(Session(), new JsonObject(), CancellationToken.None);

        Assert.That(CardKeys(), Does.Contain("GHI-3"));
    }

    [Test]
    public async Task StartWork_PutsBackAKeyTakenOffByHand()
    {
        _board.Write([new WorkstreamSidecar(CardKey, "Doing", false, false, true, true, [], null, null, Nine, Nine)
        {
            RemovedJiraKeys = ["GHI-3"],
        }]);

        await StartWork("GHI-3");

        Assert.Multiple(() =>
        {
            Assert.That(CardKeys(), Does.Contain("GHI-3"));
            Assert.That(_board.Read().Single().RemovedJiraKeys, Is.Empty);
        });
    }

    [Test]
    public async Task StartWork_ForACardNotOnTheBoard_FailsNamingTheCard()
    {
        JsonObject result = await StartWork("GHI-3", new McpSession("session-1", "gone-card", "Gone card"));

        Assert.Multiple(() =>
        {
            Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(result), Does.Contain("gone-card"));
        });
    }

    [Test]
    public async Task StartWork_ForACardNotOnTheBoard_WritesNeitherTheCardNorTheMark()
    {
        await StartWork("GHI-3", new McpSession("session-1", "gone-card", "Gone card"));

        Assert.Multiple(() =>
        {
            Assert.That(_board.Writes, Is.Zero);
            Assert.That(_work.Read(), Is.Empty);
        });
    }

    private async Task<JsonObject> StartWork(string issue, McpSession? session = null)
    {
        McpHandler handler = new(_tools, _ => session ?? Session());
        JsonObject message = new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = StartWorkTool.ToolName, ["arguments"] = new JsonObject { ["issue"] = issue } },
        };

        McpResponse response = await handler.HandleAsync("session-1", message.ToJsonString(), null, CancellationToken.None);

        return JsonNode.Parse(response.Body!)!["result"]!.AsObject();
    }

    private IMcpTool Tool(string name) => _tools.Single(tool => tool.Name == name);

    private IReadOnlyList<Workstream> Cards() =>
        WorkstreamAssembler.Assemble(
            _plans.Keys().ToDictionary(key => key, key => _plans.TryRead(key)!, StringComparer.OrdinalIgnoreCase),
            _board.Read());

    private IReadOnlyList<string> CardKeys() => Cards().Single().JiraKeys;

    private Task Show(string cardKey, string issue, CancellationToken cancellationToken)
    {
        _shown.Add((cardKey, issue));

        return Task.CompletedTask;
    }

    private static McpSession Session() => new("session-1", CardKey, "Sample card");

    private static string Text(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    private sealed class CountingBoardStore(IBoardStore inner) : IBoardStore
    {
        public int Writes { get; private set; }

        public IReadOnlyList<WorkstreamSidecar> Read() => inner.Read();

        public void Write(IReadOnlyList<WorkstreamSidecar> sidecars)
        {
            Writes++;
            inner.Write(sidecars);
        }
    }
}
