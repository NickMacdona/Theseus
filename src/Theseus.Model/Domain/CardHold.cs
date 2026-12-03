namespace Theseus.Model.Domain;

/// <summary>A card's pause: set aside on purpose, keeping its stage.</summary>
/// <param name="By">
/// The card whose session paused it, through pause_workstream, or a named pauser such as a breaker; null when the owner
/// paused it. A project's Start does not start the card while a session's pause stands.
/// </param>
/// <param name="Reason">Why it was paused, or null.</param>
/// <param name="SinceUtc">When this pause began, or null until it is first saved.</param>
public sealed record CardHold(string? By, string? Reason, DateTimeOffset? SinceUtc)
{
    /// <summary>A pause by the owner, with no reason given.</summary>
    public static CardHold ByOwner { get; } = new(null, null, null);
}
