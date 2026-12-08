using System.Text.Json;
using Theseus.Core.Persistence;

namespace Theseus.Core.Mailbox;

/// <param name="LaunchId">The launch that started the session, or null for a session the board adopted.</param>
/// <param name="HooksRegistered">Whether the board registered its hook for this session when it launched it.</param>
public sealed record SessionIndexEntry(
    string SessionId,
    string CardKey,
    string? LaunchId,
    bool HooksRegistered,
    DateTimeOffset WrittenUtc);

/// <summary>
/// Which card a session belongs to, one file per session. The board writes an entry when it launches
/// or adopts a session; the hook reads it when the session's environment does not name the card.
/// </summary>
public sealed class SessionIndex
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    private readonly string _directory;

    public SessionIndex(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        _directory = directory;
    }

    /// <exception cref="InvalidOperationException">The entry's session identifier or card key is not one.</exception>
    public void Write(SessionIndexEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (PathFor(entry.SessionId) is not { } path)
        {
            throw new InvalidOperationException($"'{entry.SessionId}' is not a session identifier, so its card cannot be indexed.");
        }

        if (!MailboxPath.IsCardKey(entry.CardKey))
        {
            throw new InvalidOperationException($"'{entry.CardKey}' is not a card key, so session {entry.SessionId} cannot be indexed under it.");
        }

        AtomicFile.WriteAllText(path, JsonSerializer.Serialize(entry, TheseusJson.Readable));
    }

    public SessionIndexEntry? Find(string? sessionId)
    {
        if (PathFor(sessionId) is not { } path || !File.Exists(path))
        {
            return null;
        }

        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            SessionIndexEntry? entry = JsonSerializer.Deserialize<SessionIndexEntry>(stream, TheseusJson.Readable);

            return entry is not null && MailboxPath.IsCardKey(entry.CardKey) ? entry : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Removes entries not written for <see cref="Retention"/>, and says how many.</summary>
    public int Sweep(DateTimeOffset now) => OldFiles.Delete(_directory, now, Retention);

    private string? PathFor(string? sessionId) =>
        Guid.TryParseExact(sessionId, "D", out Guid id) ? Path.Combine(_directory, $"{id:D}.json") : null;
}
