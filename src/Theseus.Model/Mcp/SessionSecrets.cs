using System.Security.Cryptography;
using System.Text;

namespace Theseus.Model.Mcp;

/// <summary>
/// Each launched session's secret, derived from one key Theseus keeps in its data folder, so every session has its own
/// and a session launched before a restart or an update still proves itself afterwards (Nigel, 2026-12-01). A
/// session id alone proves nothing: ids appear in tool output.
/// </summary>
public sealed class SessionSecrets
{
    private readonly byte[] _key;

    /// <summary>Creates the secrets from the key.</summary>
    public SessionSecrets(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        _key = [.. key];
    }

    /// <summary>The secret Theseus gives one session in its MCP config.</summary>
    public string For(string sessionId) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(sessionId)));

    /// <summary>Whether a presented secret is that session's, compared in constant time.</summary>
    public bool Matches(string sessionId, string? presented) =>
        presented is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(For(sessionId)), Encoding.UTF8.GetBytes(presented));
}
