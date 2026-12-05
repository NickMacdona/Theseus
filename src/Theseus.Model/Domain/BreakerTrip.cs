namespace Theseus.Model.Domain;

/// <summary>
/// A card paused after failing runs, kept on the card until the owner resumes it. While it is there nothing starts the
/// card.
/// </summary>
/// <param name="Kind">What kind of failing runs paused it.</param>
/// <param name="Detail">The sentence shown on the card and in the wait: what happened, with the figures.</param>
/// <param name="TrippedUtc">When it was paused.</param>
public sealed record BreakerTrip(BreakerKind Kind, string Detail, DateTimeOffset TrippedUtc)
{
    /// <summary>Who the pause is put down to, on the card.</summary>
    public const string PausedBy = "Theseus";

    private const string OlderPrefix = "Breaker tripped: ";
    private const string Paused = "Paused: ";
    private const string Stopped = "Stopped: ";

    /// <summary>The whole sentence in plain words, what happened and what to do; a pause recorded in older words is said in the new ones.</summary>
    public string Said => Detail.StartsWith(OlderPrefix, StringComparison.Ordinal)
        ? Paused + Detail[OlderPrefix.Length..]
            .Replace(", past its time limit and its grace, and was interrupted", ", past its time limit, so Theseus ended it", StringComparison.Ordinal)
        : Detail;

    /// <summary>The sentence without its "Paused:" or "Stopped:", for a line that already says the card is paused.</summary>
    public string Reason => Said.StartsWith(Paused, StringComparison.Ordinal) ? Said[Paused.Length..]
        : Said.StartsWith(Stopped, StringComparison.Ordinal) ? Said[Stopped.Length..]
        : Said;
}
