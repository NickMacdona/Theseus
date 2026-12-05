namespace Theseus.Model.Mcp;

/// <summary>
/// Who may use the local server: any process on this machine, for the MCP tools and the lock calls alike (Nigel,
/// 2026-12-02: a session must be able to reconnect from /mcp, and a session started by hand gets the tools). A request
/// carrying an Origin comes from a web page and is refused: no client of this server is a browser. The threat model is
/// <c>docs/threat-model.md</c>.
/// </summary>
public sealed class LocalRequestGate
{
    /// <summary>Why a request is refused, or null to answer it.</summary>
    public GateRefusal? For(string? origin) =>
        string.IsNullOrEmpty(origin) ? null : new GateRefusal(403, "Requests from web pages are refused.");
}
