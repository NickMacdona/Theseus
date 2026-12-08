using System.Text.Json;
using Theseus.Core.Persistence;

namespace Theseus.Core.Mailbox;

/// <param name="SessionId">The identifier Claude Code reports the session is running under.</param>
/// <param name="Source">Why the session started, in Claude Code's words: startup, resume, clear or compact.</param>
public sealed record SessionSeen(
    string SessionId,
    string? Source,
    string CardKey,
    string? LaunchId,
    DateTimeOffset SeenUtc);

/// <summary>
/// What the hook saw each time a session started: one file per launch, rewritten on every start
/// inside that launch. A fork, a remint or a clear changes the identifier a tab runs under, and this
/// is where the board reads the one it has now.
/// </summary>
public sealed class SessionsSeen
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    private readonly string _directory;

    public SessionsSeen(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        _directory = directory;
    }

    /// <summary>Filed under the launch when there is one, otherwise under the session.</summary>
    public void Write(SessionSeen seen)
    {
        ArgumentNullException.ThrowIfNull(seen);

        string name = seen.LaunchId ?? seen.SessionId;

        if (!MailboxPath.IsToken(name))
        {
            throw new InvalidOperationException($"'{name}' cannot name a session receipt: it is neither a launch nor a session identifier.");
        }

        AtomicFile.WriteAllText(Path.Combine(_directory, $"{name}.json"), JsonSerializer.Serialize(seen, TheseusJson.Readable));
    }

    public SessionSeen? Find(string? launchOrSessionId) =>
        MailboxPath.IsToken(launchOrSessionId) ? Parse(Path.Combine(_directory, $"{launchOrSessionId}.json")) : null;

    public IReadOnlyList<SessionSeen> All()
    {
        if (!Directory.Exists(_directory))
        {
            return [];
        }

        return [.. Directory.EnumerateFiles(_directory, "*.json")
            .Select(Parse)
            .OfType<SessionSeen>()
            .OrderBy(seen => seen.SeenUtc)];
    }

    public int Sweep(DateTimeOffset now) => OldFiles.Delete(_directory, now, Retention);

    private static SessionSeen? Parse(string path)
    {
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            return JsonSerializer.Deserialize<SessionSeen>(stream, TheseusJson.Readable);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
