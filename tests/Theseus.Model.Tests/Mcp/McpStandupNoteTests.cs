using System.Text.Json.Nodes;
using Theseus.Model.Abstractions;
using Theseus.Model.Attention;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Mcp;
using Theseus.Model.Persistence;
using Theseus.Model.Projects;
using Theseus.Model.Sessions;

namespace Theseus.Tests.Mcp;

/// <summary>
/// 1.10: what the morning standup needs from the MCP server. Every report_back is journalled, since a link keeps only its
/// latest, and standup_note lets a session put one line of its own under its card.
/// </summary>
[TestFixture]
public class McpStandupNoteTests
{
    private const string Output = @"C:\work\proposalsix-card\REPORT.md";

    private static readonly DateTimeOffset Nine = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    private string _directory = string.Empty;
    private LinkBook _book = null!;
    private PieceEvents _events = null!;
    private McpHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-mcp-standup-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _book = new LinkBook(new LinkStateStore(Path.Combine(_directory, "links.json")), new FixedClock(Nine));
        _events = new PieceEvents(new JsonLinesLog<PieceEvent>(Path.Combine(_directory, "piece-events.jsonl")),
            new PieceIdBook(Path.Combine(_directory, "piece-ids.json"), () => "piece-1"), _ => null, _ => null, () => Nine, TimeZoneInfo.Utc);
        _handler = new McpHandler(
            new WorkLog(Path.Combine(_directory, "work.jsonl")),
            () => [],
            sessionId => sessionId == "fix-session" ? new McpSession("fix-session", "fix-card", "Fix card") : null,
            () => Nine,
            TimeZoneInfo.Utc,
            links: _book,
            board: () => BoardSnapshot.Empty,
            paths: new SessionPathRule(Path.Combine(_directory, "plans"), _directory))
        {
            PieceEvents = _events,
        };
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
    public void ReportBack_JournalsTheReport_WithItsLinkVerdictAndSummary()
    {
        _book.Add(LinkKind.HandsOver, "lead-card", "fix-card");
        Link link = _book.Add(LinkKind.ReportsBack, "fix-card", "lead-card", output: Output).Link!;

        JsonNode result = Call("report_back", new JsonObject { ["document"] = Output, ["summary"] = "Fixed.", ["verdict"] = "done" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.False, Text(result));
        Assert.That(_events.Read().Single() is
        {
            Kind: PieceEventKind.Reported, By: "fix-card", Card: "lead-card", Verdict: "done", Text: "Fixed.",
        } reported && reported.Link == link.Id, Is.True);
    }

    [Test]
    public void ARefusedReportBack_JournalsNothing()
    {
        Call("report_back", new JsonObject { ["summary"] = "Fixed." });

        Assert.That(_events.Read(), Is.Empty, "there is no link to report on");
    }

    [Test]
    public void StandupNote_JournalsTheNote_ForTheSessionsCard()
    {
        JsonNode result = Call("standup_note", new JsonObject { ["text"] = "  The fix waits on a reply from support.  " });

        Assert.Multiple(() =>
        {
            Assert.That(result["isError"]!.GetValue<bool>(), Is.False, Text(result));
            Assert.That(_events.Read().Single() is { Kind: PieceEventKind.StandupNote, By: "fix-card", Text: "The fix waits on a reply from support." },
                Is.True);
        });
    }

    [TestCase("")]
    [TestCase("   ")]
    public void StandupNote_RefusesAnEmptyNote(string text)
    {
        JsonNode result = Call("standup_note", new JsonObject { ["text"] = text });

        Assert.Multiple(() =>
        {
            Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
            Assert.That(_events.Read(), Is.Empty);
        });
    }

    [Test]
    public void StandupNote_RefusesMoreThan200Characters()
    {
        JsonNode result = Call("standup_note", new JsonObject { ["text"] = new string('a', McpHandler.StandupNoteLength + 1) });

        Assert.Multiple(() =>
        {
            Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(result), Does.Contain("200"));
            Assert.That(_events.Read(), Is.Empty);
        });
    }

    [Test]
    public void StandupNote_RefusesALineBreak()
    {
        JsonNode result = Call("standup_note", new JsonObject { ["text"] = "one\ntwo" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
    }

    [Test]
    public void StandupNote_IsListed_ButAsksThePersonInTheTab_LikeAReport()
    {
        Assert.Multiple(() =>
        {
            Assert.That(TheseusMcp.ToolNames, Does.Contain("standup_note"));
            Assert.That(TheseusMcp.PreApproved, Does.Not.Contain("standup_note"));
        });
    }

    private JsonNode Call(string tool, JsonObject arguments)
    {
        string body = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments },
        }.ToJsonString();

        return JsonNode.Parse(_handler.Handle("fix-session", body, null).Body!)!["result"]!;
    }

    private static string Text(JsonNode result) => result["content"]![0]!["text"]!.GetValue<string>();

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }
}
