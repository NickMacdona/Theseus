using System.Security.Cryptography;
using System.Text;

namespace Theseus.Model.Mcp;

/// <summary>
/// Who may use the local server (Nigel, 2026-12-01): a session Theseus launched, with its own secret, for the MCP
/// tools; anyone with the lock secret, for the lock calls. A request carrying an Origin comes from a web page and is
/// refused whatever else it carries: no client of this server is a browser. The threat model is
/// <c>docs/threat-model.md</c>.
/// </summary>
public sealed class LocalRequestGate
{
    private const string Scheme = "Bearer ";

    private readonly SessionSecrets _sessions;
    private readonly Func<string, bool> _isKnown;
    private readonly string _lockSecret;

    /// <summary>Creates the gate.</summary>
    /// <param name="sessions">Each launched session's secret.</param>
    /// <param name="isKnown">Whether Theseus launched a session with this id.</param>
    /// <param name="lockSecret">The lock secret for this launch of Theseus.</param>
    public LocalRequestGate(SessionSecrets sessions, Func<string, bool> isKnown, string lockSecret)
    {
        _sessions = sessions;
        _isKnown = isKnown;
        _lockSecret = lockSecret;
    }

    /// <summary>Why an MCP request for this session is refused, or null to answer it.</summary>
    public GateRefusal? ForSession(string sessionId, string? origin, string? authorization)
    {
        if (FromAWebPage(origin) is { } refused)
        {
            return refused;
        }

        if (!_sessions.Matches(sessionId, Bearer(authorization)))
        {
            return new GateRefusal(403, "This request does not carry the session's Theseus secret. A session started before this version of Theseus needs a restart from the board.");
        }

        return _isKnown(sessionId)
            ? null
            : new GateRefusal(404, $"Theseus did not launch session {sessionId}.");
    }

    /// <summary>Why a lock call is refused, or null to answer it.</summary>
    public GateRefusal? ForLocks(string? origin, string? authorization)
    {
        if (FromAWebPage(origin) is { } refused)
        {
            return refused;
        }

        string? presented = Bearer(authorization);

        return presented is not null && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(presented), Encoding.UTF8.GetBytes(_lockSecret))
            ? null
            : new GateRefusal(403, "This lock call does not carry Theseus's lock secret. Update the tests-lock guard from Options, which installs a lock script that sends it.");
    }

    private static GateRefusal? FromAWebPage(string? origin) =>
        string.IsNullOrEmpty(origin) ? null : new GateRefusal(403, "Requests from web pages are refused.");

    private static string? Bearer(string? authorization) =>
        authorization is not null && authorization.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase)
            ? authorization[Scheme.Length..].Trim()
            : null;
}
