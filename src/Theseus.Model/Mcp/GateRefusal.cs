namespace Theseus.Model.Mcp;

/// <summary>Why the local server refused a request before reading it, and the status it answers with.</summary>
/// <param name="StatusCode">403 for a missing or wrong secret or a web page's request; 404 for a session Theseus never launched.</param>
/// <param name="Detail">One sentence a person can act on.</param>
public sealed record GateRefusal(int StatusCode, string Detail);
