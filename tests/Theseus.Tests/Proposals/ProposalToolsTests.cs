using System.Text.Json.Nodes;
using Theseus.Core.Attention;
using Theseus.Core.Mcp;
using Theseus.Core.Proposals;
using Theseus.Core.Refresh;

namespace Theseus.Tests.Proposals;

/// <summary>The proposal tools and whoami, called through the real handler the tool server uses.</summary>
[TestFixture]
public class ProposalToolsTests
{
    private const string MadeSession = "b2b2b2b2-1111-4222-8333-444455556666";

    private ProposalBed _bed = null!;
    private McpHandler _handler = null!;
    private Refreshes _refresh = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new ProposalBed();
        _refresh = new Refreshes();

        WhoAmIFacts facts = new();
        facts.Add(new ProposalWhoAmIFacts(_bed.Service));

        _handler = new McpHandler(
            [
                .. ProposalTools.Create(_bed.Service, _refresh),
                new WhoAmITool(new WorkLog(Path.Combine(_bed.Root, "work.jsonl")), key => _bed.Cards.FirstOrDefault(card => card.Key == key),
                    key => Path.Combine(_bed.Root, "plans", $"{key}.json"), facts),
            ],
            sessionId => sessionId switch
            {
                ProposalBed.ProposerSession => new McpSession(sessionId, ProposalBed.Proposer, ProposalBed.ProposerTitle),
                MadeSession => new McpSession(sessionId, "fix-the-null-total", "Fix the null total"),
                _ => null,
            });
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public void ToolNames_OffersTheFourProposalTools() =>
        Assert.That(_handler.ToolNames.Take(4), Is.EqualTo(new[] { "propose_card", "proposal_status", "withdraw_proposal", "report_back" }));

    [Test]
    public async Task ProposeCard_ReturnsAtOnceWithTheIdAndStateAndAsksForARefresh()
    {
        JsonObject result = Json(await CallAsync("propose_card", Proposal()));
        Proposal stored = (await _bed.Store.WaitingAsync(CancellationToken.None)).Single();

        Assert.Multiple(() =>
        {
            Assert.That(((string?)result["id"], (string?)result["state"], (bool?)result["recorded"], (bool?)result["updatedWaitingProposal"]),
                Is.EqualTo((stored.Id, "waiting", (bool?)true, (bool?)false)));
            Assert.That((stored.Kind, stored.WaitForIt, stored.Issue, stored.SessionId),
                Is.EqualTo((ProposalKind.Fork, true, (string?)"ABC-123", ProposalBed.ProposerSession)));
            Assert.That(_refresh.Reasons, Is.EqualTo(new[] { "errors-card proposed a card" }));
        });
    }

    [Test]
    public async Task ProposeCard_UnderAWaitingTitleSaysItUpdatedThatProposal()
    {
        JsonObject first = Json(await CallAsync("propose_card", Proposal()));
        JsonObject second = Json(await CallAsync("propose_card", Proposal()));

        Assert.That(((string?)second["id"], (bool?)second["updatedWaitingProposal"]), Is.EqualTo(((string?)first["id"], (bool?)true)));
    }

    [Test]
    public async Task ProposeCard_WithoutATitleIsAToolErrorNamingTheField()
    {
        JsonObject arguments = Proposal();
        arguments.Remove("title");

        Assert.That(Error(await CallAsync("propose_card", arguments)), Is.EqualTo("title is required."));
    }

    [Test]
    public async Task ProposeCard_WithDoneCriteriaThatAreNotAnArrayIsAToolError()
    {
        JsonObject arguments = Proposal();
        arguments["done_criteria"] = "The test passes.";

        Assert.That(Error(await CallAsync("propose_card", arguments)), Is.EqualTo("done_criteria must be an array of strings."));
    }

    [Test]
    public async Task ProposeCard_WithWaitForItThatIsNotABooleanIsAToolError()
    {
        JsonObject arguments = Proposal();
        arguments["wait_for_it"] = "yes";

        Assert.That(Error(await CallAsync("propose_card", arguments)), Is.EqualTo("wait_for_it must be true or false."));
    }

    [Test]
    public async Task ProposeCard_WithThreeAlreadyWaitingIsAToolErrorNamingTheLimit()
    {
        foreach (string title in new[] { "One", "Two", "Three" })
        {
            await _bed.ProposeAsync(title);
        }

        Assert.That(Error(await CallAsync("propose_card", Proposal())), Does.StartWith("Card errors-card has 3 proposals waiting for the owner (")
            .And.EndWith("); the most is 3."));
    }

    [Test]
    public async Task ProposalStatus_ListsEachProposalWithItsStateTheCardItBecameAndTheOwnersNote()
    {
        Proposal approved = await _bed.ProposeAsync("Fix the null total");
        Proposal rejected = await _bed.ProposeAsync("Rewrite the importer");
        Proposal waiting = await _bed.ProposeAsync("Check the exporter");
        await _bed.Service.ApproveAsync(ProposalBed.Proposer, approved.Id, new ApprovalChoices(StartNow: false), CancellationToken.None);
        await _bed.Service.RejectAsync(ProposalBed.Proposer, rejected.Id, "Too large.", CancellationToken.None);

        JsonObject status = Json(await CallAsync("proposal_status", new JsonObject()));
        JsonArray proposals = status["proposals"]!.AsArray();

        Assert.Multiple(() =>
        {
            Assert.That((string?)status["card"], Is.EqualTo(ProposalBed.Proposer));
            Assert.That(proposals.Select(proposal => ((string?)proposal!["id"], (string?)proposal["state"])), Is.EqualTo(new[]
            {
                ((string?)approved.Id, (string?)"approved"), (rejected.Id, "rejected"), (waiting.Id, "waiting"),
            }));
            Assert.That(((string?)proposals[0]!["card"]!["key"], (string?)proposals[0]!["card"]!["title"], (bool?)proposals[0]!["card"]!["onBoard"]),
                Is.EqualTo(((string?)"fix-the-null-total", (string?)"Fix the null total", (bool?)true)));
            Assert.That(proposals[0]!["report"], Is.Null);
            Assert.That((string?)proposals[1]!["ownerNote"], Is.EqualTo("Too large."));
            Assert.That(proposals[2]!.AsObject().ContainsKey("card"), Is.False);
        });
    }

    [Test]
    public async Task ProposalStatus_GivenAnIdShowsTheReportThatCameBack()
    {
        Proposal proposal = await ApprovedAsync();
        string document = Path.Combine(_bed.Work, "findings.md");
        File.WriteAllText(document, "Findings.");
        await CallAsync("report_back", new JsonObject { ["text"] = "Fixed.", ["file"] = document }, MadeSession);

        JsonObject one = Json(await CallAsync("proposal_status", new JsonObject { ["id"] = proposal.Id }));

        Assert.That(((string?)one["id"], (string?)one["report"]!["text"], (string?)one["report"]!["file"]),
            Is.EqualTo((proposal.Id, (string?)"Fixed.", (string?)document)));
    }

    [Test]
    public async Task ProposalStatus_GivenAnIdTheCardDoesNotHaveIsAToolError() =>
        Assert.That(Error(await CallAsync("proposal_status", new JsonObject { ["id"] = "P0000000" })),
            Is.EqualTo("There is no proposal P0000000 on card errors-card."));

    [Test]
    public async Task WithdrawProposal_TakesAWaitingProposalBack()
    {
        Proposal proposal = await _bed.ProposeAsync();

        JsonObject result = Json(await CallAsync("withdraw_proposal", new JsonObject { ["id"] = proposal.Id }));

        Assert.That(((string?)result["id"], (string?)result["state"]), Is.EqualTo((proposal.Id, "withdrawn")));
    }

    [Test]
    public async Task WithdrawProposal_WithoutAnIdIsAToolError() =>
        Assert.That(Error(await CallAsync("withdraw_proposal", new JsonObject())), Is.EqualTo("id is required."));

    [Test]
    public async Task WithdrawProposal_OfADecidedProposalIsAToolErrorNamingItsState()
    {
        Proposal proposal = await ApprovedAsync();

        Assert.That(Error(await CallAsync("withdraw_proposal", new JsonObject { ["id"] = proposal.Id })),
            Is.EqualTo($"Proposal {proposal.Id} is already approved."));
    }

    [Test]
    public async Task WithdrawProposal_ByACardThatDidNotProposeItIsAToolError()
    {
        Proposal proposal = await ApprovedAsync();
        ProposalOutcome child = await _bed.Service.ProposeAsync(_bed.Request(title: "Child work", card: "fix-the-null-total"), CancellationToken.None);

        string error = Error(await CallAsync("withdraw_proposal", new JsonObject { ["id"] = child.Proposal!.Id }));

        Assert.Multiple(() =>
        {
            Assert.That(error, Is.EqualTo($"There is no proposal {child.Proposal.Id} on card errors-card."));
            Assert.That(_bed.StoredAsync(child.Proposal.Id, proposal.MadeCardKey!).Result.State, Is.EqualTo(ProposalState.Waiting));
        });
    }

    [Test]
    public async Task ReportBack_SaysWhichProposalAndCardTheReportWentTo()
    {
        Proposal proposal = await ApprovedAsync();

        JsonObject result = Json(await CallAsync("report_back", new JsonObject { ["text"] = "Fixed." }, MadeSession));

        Assert.Multiple(() =>
        {
            Assert.That(((bool?)result["delivered"], (string?)result["proposal"], (string?)result["to"]),
                Is.EqualTo(((bool?)true, (string?)proposal.Id, (string?)ProposalBed.Proposer)));
            Assert.That(_bed.Mailbox.Pending(ProposalBed.Proposer).Select(message => message.Id), Does.Contain((string?)result["message"]));
        });
    }

    [Test]
    public async Task ReportBack_FromACardNotMadeFromAProposalIsAToolErrorSayingSo() =>
        Assert.That(Error(await CallAsync("report_back", new JsonObject { ["text"] = "Fixed." })),
            Is.EqualTo("Card errors-card was not made from a proposal, so there is no proposing card to report to."));

    [Test]
    public async Task WhoAmI_TellsACardMadeFromAProposalWhoProposedItTheBriefTheCriteriaAndTheReportAsked()
    {
        Proposal proposal = await _bed.ProposeAsync(reportBack: "The commit and what you found.");
        await _bed.Service.ApproveAsync(ProposalBed.Proposer, proposal.Id, new ApprovalChoices(StartNow: false), CancellationToken.None);

        JsonObject who = Json(await CallAsync("whoami", new JsonObject(), MadeSession));
        JsonObject facts = who["madeFromProposal"]!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That((string?)who["workstream"], Is.EqualTo("fix-the-null-total"));
            Assert.That(((string?)facts["id"], (string?)facts["proposedBy"]!["card"], (string?)facts["proposedBy"]!["title"]),
                Is.EqualTo((proposal.Id, (string?)ProposalBed.Proposer, (string?)ProposalBed.ProposerTitle)));
            Assert.That(((string?)facts["brief"], (string?)facts["reportAsked"]), Is.EqualTo((_bed.Brief, (string?)"The commit and what you found.")));
            Assert.That(facts["doneCriteria"]!.AsArray().Select(line => (string?)line), Is.EqualTo(new[] { "The importer test passes." }));
        });
    }

    [Test]
    public async Task WhoAmI_SaysNothingOfProposalsToACardThatWasNotMadeFromOne()
    {
        await _bed.ProposeAsync();

        JsonObject who = Json(await CallAsync("whoami", new JsonObject()));

        Assert.That(who.ContainsKey("madeFromProposal"), Is.False);
    }

    private JsonObject Proposal() => new()
    {
        ["title"] = "Fix the null total",
        ["opening"] = "Fix the null total in the importer. Start with the brief.",
        ["brief"] = _bed.Brief,
        ["done_criteria"] = new JsonArray("The importer test passes."),
        ["kind"] = "fork",
        ["issue"] = "abc-123",
        ["wait_for_it"] = true,
        ["report_back"] = "The commit.",
    };

    private async Task<Proposal> ApprovedAsync()
    {
        Proposal proposal = await _bed.ProposeAsync();
        ApprovalOutcome outcome = await _bed.Service.ApproveAsync(ProposalBed.Proposer, proposal.Id, new ApprovalChoices(StartNow: false),
            CancellationToken.None);

        Assert.That(outcome.Refusal, Is.Null);

        return outcome.Proposal!;
    }

    private async Task<JsonObject> CallAsync(string tool, JsonObject arguments, string sessionId = ProposalBed.ProposerSession)
    {
        JsonObject request = new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments },
        };

        McpResponse response = await _handler.HandleAsync(sessionId, request.ToJsonString(), null, CancellationToken.None);

        return JsonNode.Parse(response.Body!)!["result"]!.AsObject();
    }

    private static JsonObject Json(JsonObject result)
    {
        Assert.That((bool?)result["isError"], Is.False, result.ToJsonString());

        return JsonNode.Parse((string)result["content"]![0]!["text"]!)!.AsObject();
    }

    private static string Error(JsonObject result)
    {
        Assert.That((bool?)result["isError"], Is.True, result.ToJsonString());

        return (string)result["content"]![0]!["text"]!;
    }

    private sealed class Refreshes : IRefreshRequests
    {
        public List<string> Reasons { get; } = [];

        public void Request(string reason) => Reasons.Add(reason);
    }
}
