using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.Attention;
using Theseus.Core.Domain;
using Theseus.Core.Stopping;

namespace Theseus.Core.Mcp;

public sealed class WhoAmITool : IMcpTool
{
    public const string ToolName = "whoami";

    private readonly WorkLog _work;
    private readonly Func<string, Workstream?> _card;
    private readonly Func<string, string> _cardFile;

    /// <param name="card">The card with this key as the board holds it, or null when there is none.</param>
    /// <param name="cardFile">Where the card with this key is kept on the board.</param>
    public WhoAmITool(WorkLog work, Func<string, Workstream?> card, Func<string, string> cardFile)
    {
        _work = work;
        _card = card;
        _cardFile = cardFile;
    }

    /// <inheritdoc />
    public string Name => ToolName;

    /// <inheritdoc />
    public JsonObject Descriptor => McpToolContent.Descriptor(ToolName,
        "Which workstream this session is and the issue it is currently working on; the path of the workstream's "
        + "handover notes (the file a stop request names) and whether that file exists; and the workstream's card file on the board.",
        new JsonObject());

    /// <inheritdoc />
    public Task<JsonObject> CallAsync(McpSession session, JsonObject arguments, CancellationToken cancellationToken)
    {
        if (_card(session.WorkstreamKey) is not { } card)
        {
            return Task.FromResult(McpToolContent.Result(
                $"The card {session.WorkstreamKey} that launched this session is no longer on the board.", isError: true));
        }

        string handover = HandoffPath.For(card);

        return Task.FromResult(McpToolContent.Result(new JsonObject
        {
            ["sessionId"] = session.SessionId,
            ["workstream"] = session.WorkstreamKey,
            ["title"] = session.WorkstreamTitle,
            ["workingOn"] = WorkIssue.Current(_work, session.SessionId),
            ["handoverNotes"] = handover,
            ["handoverNotesExist"] = File.Exists(handover),
            ["cardFile"] = _cardFile(session.WorkstreamKey),
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true })));
    }
}
