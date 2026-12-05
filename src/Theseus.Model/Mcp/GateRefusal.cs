namespace Theseus.Model.Mcp;

/// <summary>Why the local server refused a request before reading it, and the status it answers with.</summary>
/// <param name="StatusCode">403: the request came from a web page.</param>
/// <param name="Detail">One sentence a person can act on.</param>
public sealed record GateRefusal(int StatusCode, string Detail);
