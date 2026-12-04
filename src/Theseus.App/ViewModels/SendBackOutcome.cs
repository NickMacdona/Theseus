namespace Theseus.App.ViewModels;

/// <summary>What sending a report back did: refused, saying why, or sent, saying how its card is told.</summary>
/// <param name="Refusal">Why nothing was sent back, or null when it was.</param>
/// <param name="Told">How the card is told, when it was sent back.</param>
public sealed record SendBackOutcome(string? Refusal, string Told);
