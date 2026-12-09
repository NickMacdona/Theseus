namespace Theseus.Core.Mailbox;

/// <summary>
/// The only place a card key or a message identifier becomes a path. Both reach the hook from
/// outside (the environment, a file), so both are checked before they are combined with anything.
/// </summary>
public static class MailboxPath
{
    public const string PendingFolder = "pending";

    public const string DeliveredFolder = "delivered";

    public const string ExpiredFolder = "expired";

    public const string ClosedFolder = "closed";

    public const string WithdrawnFolder = "withdrawn";

    public const string DetailFolder = "detail";

    private static readonly char[] InvalidNameCharacters = Path.GetInvalidFileNameChars();

    public static bool IsCardKey(string? cardKey) =>
        !string.IsNullOrWhiteSpace(cardKey)
        && cardKey.Length <= 120
        && cardKey.IndexOfAny(InvalidNameCharacters) < 0
        && cardKey[0] is not ('.' or ' ')
        && cardKey[^1] is not ('.' or ' ');

    /// <summary>Also the shape of a launch identifier: a token safe to use as a file name.</summary>
    public static bool IsToken(string? id) =>
        !string.IsNullOrEmpty(id)
        && id.Length <= 64
        && char.IsAsciiLetterOrDigit(id[0])
        && id.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    public static bool IsSessionId(string? sessionId) => Guid.TryParseExact(sessionId, "D", out _);

    /// <summary>A card's folder, or null when the key is not one.</summary>
    public static string? Card(string root, string? cardKey) =>
        IsCardKey(cardKey) ? Path.Combine(root, cardKey!) : null;

    /// <summary>Sorts by creation time under an ordinal comparison, which is the order of delivery.</summary>
    public static string FileName(SessionMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return $"{message.CreatedUtc.UtcDateTime:yyyyMMdd'T'HHmmssfffffff}-{message.Id}.json";
    }
}
