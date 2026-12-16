using System.Text.Json.Nodes;
using Theseus.Core.Mcp;

namespace Theseus.Core.Proposals;

/// <summary>What <c>whoami</c> says to a card that was made from a proposal. Nothing for any other card.</summary>
public sealed class ProposalWhoAmIFacts(ProposalService service) : IWhoAmIFacts
{
    public const string Property = "madeFromProposal";

    public async Task AddAsync(McpSession session, JsonObject facts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(facts);

        if (await service.OriginAsync(session.WorkstreamKey, cancellationToken).ConfigureAwait(false) is not { } origin)
        {
            return;
        }

        facts[Property] = new JsonObject
        {
            ["id"] = origin.ProposalId,
            ["proposedBy"] = new JsonObject { ["card"] = origin.ProposerKey, ["title"] = origin.ProposerTitle },
            ["brief"] = origin.Brief,
            ["doneCriteria"] = new JsonArray([.. origin.DoneCriteria.Select(line => (JsonNode?)line)]),
            ["reportAsked"] = origin.ReportBack,
        };
    }
}
