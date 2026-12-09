using System.Text.Json.Nodes;
using Theseus.Core.Mcp;
using Theseus.Core.Walk;

namespace Theseus.Tests.Walk;

[TestFixture]
public class WalkCaseTests
{
    private static readonly McpSession Session = new("session-a", WalkBed.CardA.Key, WalkBed.CardA.Title);

    private WalkBed _bed = null!;
    private string _evidence = null!;

    [SetUp]
    public async Task SetUp()
    {
        _bed = new WalkBed();
        _evidence = Path.Combine(_bed.Root, "screen.png");
        await File.WriteAllBytesAsync(_evidence, [1, 2, 3]);
        await _bed.ObserveAsync(WalkBed.Card(WalkBed.CardA, "Doing"));
        await _bed.ObserveAsync(WalkBed.Card(WalkBed.CardA, "Plain"));
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task RecordCase_RecordsTheCaseInTheCurrentPassWithItsCounts()
    {
        await RecordAsync("sign in", "passed");
        CaseOutcome outcome = await RecordAsync("search", "failed", "no results", _evidence);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Refusal, Is.Null);
            Assert.That(outcome.Case!.Latest, Is.EqualTo(new CaseRecord(CaseResult.Failed, "no results", _evidence, _bed.Clock.UtcNow)));
            Assert.That(outcome.Pass!.Counts, Is.EqualTo(new CaseCounts(1, 1, 0, 0)));
            Assert.That(outcome.Pass.Counts.Text, Is.EqualTo("1 passed, 1 failed"));
        });
    }

    [Test]
    public async Task RecordCase_AgainReplacesTheResultAndKeepsTheEarlierOnes()
    {
        await RecordAsync("search", "failed", "no results");
        DateTimeOffset first = _bed.Clock.UtcNow;
        _bed.Clock.Advance(TimeSpan.FromMinutes(5));

        CaseOutcome outcome = await RecordAsync("Search", "passed");

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Pass!.Cases, Has.Count.EqualTo(1));
            Assert.That(outcome.Case!.Name, Is.EqualTo("search"), "a name matches whatever its case");
            Assert.That(outcome.Case.Latest.Result, Is.EqualTo(CaseResult.Passed));
            Assert.That(outcome.Case.Earlier, Is.EqualTo(new[] { new CaseRecord(CaseResult.Failed, "no results", null, first) }));
            Assert.That(outcome.Pass.Counts, Is.EqualTo(new CaseCounts(1, 0, 0, 0)));
        });
    }

    [Test]
    public async Task RecordCase_RefusesANewCaseBeyondTheCapOfAPass()
    {
        for (int index = 0; index < WalkService.MaxCasesPerPass; index++)
        {
            Assert.That((await RecordAsync($"case {index}", "skipped")).Refusal, Is.Null);
        }

        CaseOutcome outcome = await RecordAsync("one more", "passed");

        Assert.That(outcome.Refusal, Is.EqualTo($"This pass already has {WalkService.MaxCasesPerPass} cases, the most a pass can hold; no new case can be added to it."));
    }

    [Test]
    public async Task RecordCase_RefusesANoteOverTheLimit()
    {
        CaseOutcome outcome = await RecordAsync("search", "passed", new string('n', WalkService.MaxNoteLength + 1));

        Assert.That(outcome.Refusal, Does.StartWith($"note is {WalkService.MaxNoteLength + 1} characters long; a note is at most {WalkService.MaxNoteLength}."));
    }

    [Test]
    public async Task RecordCase_RefusesEvidenceThatDoesNotExist()
    {
        string missing = Path.Combine(_bed.Root, "missing.png");

        CaseOutcome outcome = await RecordAsync("search", "passed", evidence: missing);

        Assert.That(outcome.Refusal, Is.EqualTo($"The evidence file {missing} does not exist."));
    }

    [Test]
    public async Task RecordCase_RefusesAnUnknownResult()
    {
        CaseOutcome outcome = await RecordAsync("search", "fine");

        Assert.That(outcome.Refusal, Is.EqualTo("result must be one of passed, failed, blocked, skipped; it was \"fine\"."));
    }

    [Test]
    public async Task RecordCase_OutsideAStageIsRefused()
    {
        await _bed.ObserveAsync(WalkBed.Card(WalkBed.CardA, "Done"));

        CaseOutcome outcome = await RecordAsync("search", "passed");

        Assert.That(outcome.Refusal, Is.EqualTo(WalkText.NotInStage));
    }

    [Test]
    public async Task RecordCaseTool_ReturnsTheCaseAndThePassCounts()
    {
        IMcpTool tool = WalkTools.Create(_bed.Service).Single(candidate => candidate.Name == WalkTools.Record);

        JsonObject result = await tool.CallAsync(Session, new JsonObject
        {
            ["name"] = "search",
            ["result"] = "blocked",
            ["note"] = "the stack was down",
            ["evidence"] = _evidence,
        }, CancellationToken.None);
        JsonObject body = Body(result);

        Assert.Multiple(() =>
        {
            Assert.That((bool)result["isError"]!, Is.False);
            Assert.That((string?)body["case"]!["name"], Is.EqualTo("search"));
            Assert.That((string?)body["case"]!["result"], Is.EqualTo("blocked"));
            Assert.That((string?)body["case"]!["evidence"], Is.EqualTo(_evidence));
            Assert.That((string?)body["pass"]!["stage"], Is.EqualTo("Plain"));
            Assert.That((int)body["pass"]!["counts"]!["blocked"]!, Is.EqualTo(1));
            Assert.That((string?)body["pass"]!["summary"], Is.EqualTo("1 case: 1 blocked."));
        });
    }

    [Test]
    public async Task ListCasesTool_ListsTheCurrentPassesCases()
    {
        await RecordAsync("sign in", "passed");
        await RecordAsync("search", "failed");
        IMcpTool tool = WalkTools.Create(_bed.Service).Single(candidate => candidate.Name == WalkTools.List);

        JsonObject body = Body(await tool.CallAsync(Session, [], CancellationToken.None));

        Assert.Multiple(() =>
        {
            Assert.That(((JsonArray)body["cases"]!).Select(item => (string?)item!["name"]), Is.EqualTo(new[] { "sign in", "search" }));
            Assert.That((string?)body["summary"], Is.EqualTo("2 cases: 1 passed, 1 failed."));
        });
    }

    [Test]
    public async Task Tools_OutsideAStageReturnAnErrorResult()
    {
        await _bed.ObserveAsync(WalkBed.Card(WalkBed.CardA, "Done"));

        IReadOnlyList<JsonObject> results =
        [
            .. await Task.WhenAll(WalkTools.Create(_bed.Service).Select(tool =>
                tool.CallAsync(Session, new JsonObject { ["name"] = "search", ["result"] = "passed" }, CancellationToken.None))),
        ];

        Assert.That(results.Select(result => ((bool)result["isError"]!, (string?)result["content"]![0]!["text"])),
            Is.EqualTo(new[] { (true, WalkText.NotInStage), (true, WalkText.NotInStage) }));
    }

    private Task<CaseOutcome> RecordAsync(string name, string result, string? note = null, string? evidence = null) =>
        _bed.Service.RecordCaseAsync(WalkBed.CardA.Key, name, result, note, evidence, CancellationToken.None);

    private static JsonObject Body(JsonObject result) => (JsonObject)JsonNode.Parse((string)result["content"]![0]!["text"]!)!;
}
