using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Mcp;
using Theseus.Core.Refresh;

namespace Theseus.Core.Proposals;

/// <summary>The session's side of proposals, one tool each. Every call is about the calling session's own card.</summary>
public static class ProposalTools
{
    public const string Propose = "propose_card";
    public const string Status = "proposal_status";
    public const string Withdraw = "withdraw_proposal";
    public const string ReportBack = "report_back";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static IReadOnlyList<IMcpTool> Create(ProposalService service, IRefreshRequests refresh) =>
    [
        new ProposeTool(service, refresh),
        new StatusTool(service),
        new WithdrawTool(service, refresh),
        new ReportBackTool(service, refresh),
    ];

    public static JsonObject Describe(ProposalView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        Proposal proposal = view.Proposal;
        JsonObject described = new()
        {
            ["id"] = proposal.Id,
            ["state"] = ProposalText.Describe(proposal.State),
            ["title"] = proposal.Title,
            ["kind"] = ProposalText.Describe(proposal.Kind),
            ["brief"] = proposal.Brief,
            ["doneCriteria"] = new JsonArray([.. proposal.DoneCriteria.Select(line => (JsonNode?)line)]),
            ["issue"] = proposal.Issue,
            ["waitForIt"] = proposal.WaitForIt,
            ["reportAsked"] = proposal.ReportBack,
            ["proposedUtc"] = proposal.CreatedUtc,
        };

        if (proposal.DecidedUtc is { } decided)
        {
            described["decidedUtc"] = decided;
        }

        if (proposal.State == ProposalState.Rejected)
        {
            described["ownerNote"] = proposal.OwnerNote;
        }

        if (proposal.State == ProposalState.Approved)
        {
            described["card"] = new JsonObject
            {
                ["key"] = proposal.MadeCardKey,
                ["title"] = proposal.MadeCardTitle,
                ["onBoard"] = view.MadeCardOnBoard,
            };
            described["notStarted"] = proposal.StartProblem;
            described["report"] = proposal.Report is { } report
                ? new JsonObject { ["text"] = report.Text, ["file"] = report.File, ["atUtc"] = report.AtUtc }
                : null;
        }

        return described;
    }

    private static JsonObject Json(JsonObject result) => McpToolContent.Result(result.ToJsonString(Indented));

    private static JsonObject Error(string refusal) => McpToolContent.Result(refusal, isError: true);

    private sealed class ProposeTool(ProposalService service, IRefreshRequests refresh) : IMcpTool
    {
        public string Name => Propose;

        public JsonObject Descriptor => McpToolContent.Descriptor(Propose,
            "Records a proposal for a new card on the board and returns at once with the proposal's id and state; it does not wait. "
            + "The board's owner approves or rejects it. A message beginning \"Proposal <id>\" is delivered to this session's card when "
            + "that happens: an approval names the new card. "
            + $"A card can have at most {ProposalText.MaxWaiting} proposals waiting. Proposing under the title of one still waiting changes that one.",
            new JsonObject
            {
                ["title"] = McpToolContent.Property($"The new card's title, at most {ProposalText.MaxTitleLength} characters."),
                ["opening"] = McpToolContent.Property(
                    $"The words the new card's session opens with, at most {ProposalText.MaxOpeningLength} characters. They are passed on unchanged and nothing is added to them."),
                ["brief"] = McpToolContent.Property(
                    $"Full path of an existing file describing the work, at most {ProposalText.MaxBriefBytes / 1024} KB. Not another card's handover notes."),
                ["done_criteria"] = new JsonObject
                {
                    ["type"] = "array",
                    ["items"] = new JsonObject { ["type"] = "string" },
                    ["description"] = $"What done means: 1 to {ProposalText.MaxCriteria} lines of at most {ProposalText.MaxCriterionLength} characters each.",
                },
                ["kind"] = new JsonObject
                {
                    ["type"] = "string",
                    ["enum"] = new JsonArray("fork", "fresh"),
                    ["description"] = "fork: the new session starts as a fork of this session, with its conversation. fresh: the new session starts with no history.",
                },
                ["issue"] = McpToolContent.Property(WorkIssue.KeyDescription + " Shown on the new card."),
                ["wait_for_it"] = new JsonObject
                {
                    ["type"] = "boolean",
                    ["description"] = "When the card is made, this session's card is linked as blocked by it.",
                },
                ["report_back"] = McpToolContent.Property(
                    $"What this session's card wants to hear back when the work is done, at most {ProposalText.MaxReportBackLength} characters. The new card's session reads it with whoami."),
            },
            "title", "opening", "brief", "done_criteria", "kind");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            if (!TryLines(arguments["done_criteria"], out IReadOnlyList<string>? criteria))
            {
                return Error("done_criteria must be an array of strings.");
            }

            bool wait = false;

            if (arguments["wait_for_it"] is { } asked && !(asked is JsonValue value && value.TryGetValue(out wait)))
            {
                return Error("wait_for_it must be true or false.");
            }

            ProposalOutcome outcome = await service.ProposeAsync(new ProposalRequest(session.WorkstreamKey, session.SessionId,
                McpToolContent.Text(arguments["title"]), McpToolContent.Text(arguments["opening"]), McpToolContent.Text(arguments["brief"]),
                criteria, McpToolContent.Text(arguments["kind"]), McpToolContent.Text(arguments["issue"]), wait,
                McpToolContent.Text(arguments["report_back"])), cancellationToken).ConfigureAwait(false);

            if (outcome.Proposal is not { } proposal)
            {
                return Error(outcome.Refusal!);
            }

            refresh.Request($"{session.WorkstreamKey} proposed a card");

            return Json(new JsonObject
            {
                ["id"] = proposal.Id,
                ["state"] = ProposalText.Describe(proposal.State),
                ["recorded"] = true,
                ["updatedWaitingProposal"] = outcome.Updated,
            });
        }

        private static bool TryLines(JsonNode? node, out IReadOnlyList<string>? lines)
        {
            lines = null;

            if (node is null)
            {
                return true;
            }

            if (node is not JsonArray array)
            {
                return false;
            }

            List<string> read = [];

            foreach (JsonNode? entry in array)
            {
                if (McpToolContent.Text(entry) is not { } line)
                {
                    return false;
                }

                read.Add(line);
            }

            lines = read;

            return true;
        }
    }

    private sealed class StatusTool(ProposalService service) : IMcpTool
    {
        public string Name => Status;

        public JsonObject Descriptor => McpToolContent.Descriptor(Status,
            "Lists the proposals this session's card has made, each with its state: waiting, approved with the card it became, "
            + "rejected with the owner's note, or withdrawn. An approved one also says whether a report has come back, with its text and file. "
            + "Given an id, returns that one proposal.",
            new JsonObject { ["id"] = McpToolContent.Property("A proposal id. Leave out to list them all.") });

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            string card = session.WorkstreamKey;
            IReadOnlyList<ProposalView> views = await service.ListAsync(card, cancellationToken).ConfigureAwait(false);

            if (McpToolContent.Text(arguments["id"]) is { Length: > 0 } id)
            {
                return views.FirstOrDefault(view => string.Equals(view.Proposal.Id, id, StringComparison.OrdinalIgnoreCase)) is { } one
                    ? Json(Describe(one))
                    : Error(ProposalText.NoSuch(id, card));
            }

            return Json(new JsonObject
            {
                ["card"] = card,
                ["proposals"] = new JsonArray([.. views.Select(view => (JsonNode?)Describe(view))]),
            });
        }
    }

    private sealed class WithdrawTool(ProposalService service, IRefreshRequests refresh) : IMcpTool
    {
        public string Name => Withdraw;

        public JsonObject Descriptor => McpToolContent.Descriptor(Withdraw,
            "Takes back a waiting proposal of this session's card, which takes it off the owner's list. Nothing is delivered for it afterwards.",
            new JsonObject { ["id"] = McpToolContent.Property("The proposal id.") },
            "id");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            if (McpToolContent.Text(arguments["id"]) is not { Length: > 0 } id)
            {
                return Error("id is required.");
            }

            ProposalOutcome outcome = await service.WithdrawAsync(session.WorkstreamKey, id, cancellationToken).ConfigureAwait(false);

            if (outcome.Proposal is not { } withdrawn)
            {
                return Error(outcome.Refusal!);
            }

            refresh.Request($"{session.WorkstreamKey} withdrew a proposal");

            return Json(Describe(new ProposalView(withdrawn, false)));
        }
    }

    private sealed class ReportBackTool(ProposalService service, IRefreshRequests refresh) : IMcpTool
    {
        public string Name => ReportBack;

        public JsonObject Descriptor => McpToolContent.Descriptor(ReportBack,
            "For a card that was made from a proposal: records a report on that proposal and delivers it as a message to the card that proposed it. "
            + "Each call is delivered; the latest is the one kept on the proposal. whoami names the proposing card and what report it asked for.",
            new JsonObject
            {
                ["text"] = McpToolContent.Property($"The report, at most {ProposalText.MaxReportLength} characters."),
                ["file"] = McpToolContent.Property("Full path of an existing file holding a longer document. Optional."),
            },
            "text");

        public async Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
        {
            ReportOutcome outcome = await service.ReportBackAsync(session.WorkstreamKey, session.WorkstreamTitle, session.SessionId,
                McpToolContent.Text(arguments["text"]), McpToolContent.Text(arguments["file"]), cancellationToken).ConfigureAwait(false);

            if (outcome.Proposal is not { } proposal)
            {
                return Error(outcome.Refusal!);
            }

            refresh.Request($"{session.WorkstreamKey} reported back");

            return Json(new JsonObject
            {
                ["delivered"] = true,
                ["proposal"] = proposal.Id,
                ["to"] = proposal.CardKey,
                ["message"] = outcome.MessageId,
            });
        }
    }
}
