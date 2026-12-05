using System.Text.Json.Nodes;
using Theseus.Model.Domain;
using Theseus.Model.Mcp;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;

namespace Theseus.Tests.Mcp;

/// <summary>record_review and record_tests: each is the Review or Tests card's own, and the pass is written once both are in.</summary>
[TestFixture]
public class CheckToolsTests
{
    private string _folder = null!;
    private CheckTools _tools = null!;
    private List<string> _finished = null!;

    private static readonly Dictionary<string, Workstream> Cards = new(StringComparer.OrdinalIgnoreCase)
    {
        ["builder"] = ProjectCards.Card("builder", "p", "login"),
        ["review"] = ProjectCards.Card("review", "p", role: WorkstreamRole.Reviewer) with { ChecksFor = "builder" },
        ["tests"] = ProjectCards.Card("tests", "p", role: WorkstreamRole.Tester) with { ChecksFor = "builder" },
    };

    [SetUp]
    public void SetUp()
    {
        _folder = Directory.CreateTempSubdirectory("theseus-check-tools-").FullName;
        _finished = [];
        _tools = new CheckTools(key => Cards.GetValueOrDefault(key),
            key => key == "builder" ? new CheckStepFacts("builder", "Build the login", "login", _folder, "nigel/theseus", string.Empty, DateTimeOffset.UnixEpoch) : null,
            folder => new StepCheckRecords(folder), () => DateTimeOffset.UnixEpoch);
        _tools.PassFinished += _finished.Add;
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    private ProjectToolOutcome Call(string tool, string card, JsonObject arguments) => _tools.Call(tool, new McpSession("s", card, card), arguments);

    private static JsonObject AReview => new()
    {
        ["commit"] = "abc1234",
        ["findings"] = new JsonArray(
            new JsonObject { ["kind"] = "PartialClass", ["text"] = "ShellViewModel.Checks.cs splits the shell to shorten it." },
            new JsonObject { ["kind"] = "no such kind", ["text"] = "Something else." }),
        ["comments"] = "Mostly clear.\nSee the findings.",
    };

    private static JsonObject ATestRun => new()
    {
        ["commit"] = "abc1234",
        ["run"] = 4612,
        ["failed"] = 0,
        ["scenarios"] = new JsonArray(new JsonObject { ["name"] = "login", ["passed"] = true, ["reason"] = "signs in\nand more" }),
    };

    [Test]
    public void BothHalvesRecorded_WriteOnePass_AndTellTheBuildersCard()
    {
        Assert.That(Call(CheckTools.RecordReview, "review", AReview).Text, Does.StartWith("Recorded your half of pass 1"));
        Assert.That(_finished, Is.Empty);

        ProjectToolOutcome outcome = Call(CheckTools.RecordTests, "tests", ATestRun);

        Assert.That(outcome.Text, Does.StartWith("Recorded. Pass 1 is complete"));
        Assert.That(_finished, Is.EqualTo(new[] { "builder" }));

        CheckPass pass = new StepCheckRecords(_folder).Read().Passes.Single();
        Assert.That(pass.Review.Findings.Select(finding => (finding.Id, finding.Kind)),
            Is.EqualTo(new[] { ("1.1", FindingKind.PartialClass), ("1.2", FindingKind.Other) }));
        Assert.That(pass.Review.Comments, Is.EqualTo("Mostly clear.\nSee the findings."));
        Assert.That(pass.Tests.Scenarios.Single(), Is.EqualTo(new ScenarioVerdict("login", true, "signs in")));
    }

    [TestCase("builder")]
    [TestCase("tests")]
    public void OnlyTheReviewCard_RecordsAReview(string card)
    {
        Assert.That(Call(CheckTools.RecordReview, card, AReview).IsError, Is.True);
    }

    [Test]
    public void AHalfWithNoCommit_IsRefused()
    {
        JsonObject review = AReview;
        review.Remove("commit");

        Assert.That(Call(CheckTools.RecordReview, "review", review).Text, Does.Contain("git rev-parse HEAD"));
    }
}
