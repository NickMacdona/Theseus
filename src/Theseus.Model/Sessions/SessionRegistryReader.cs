using System.Text.Json;
using Theseus.Model.Diagnostics;

namespace Theseus.Model.Sessions;

/// <inheritdoc />
public sealed class SessionRegistryReader : IClaudeSessionRegistry
{
    private static readonly JsonSerializerOptions SerialiserOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private readonly string _directory;
    private readonly IProcessProbe _probe;

    /// <summary>Creates a reader over a session registry directory.</summary>
    public SessionRegistryReader(string directory, IProcessProbe probe)
    {
        _directory = directory;
        _probe = probe;
    }

    /// <summary>The registry directory Claude Code writes to for the current user.</summary>
    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "sessions");

    /// <inheritdoc />
    public SessionRegistrySnapshot Read()
    {
        if (!Directory.Exists(_directory))
        {
            return SessionRegistrySnapshot.Empty;
        }

        List<LiveSession> live = new List<LiveSession>();
        int corpses = 0;
        int unreadable = 0;

        foreach (string file in Directory.EnumerateFiles(_directory, "*.json"))
        {
            SessionRegistryEntry? entry = TryRead(file);
            if (entry is null)
            {
                unreadable++;
                continue;
            }

            if (string.IsNullOrWhiteSpace(entry.SessionId) || entry.Pid <= 0)
            {
                unreadable++;
                continue;
            }

            if (!IsAlive(entry))
            {
                corpses++;
                continue;
            }

            live.Add(new LiveSession(
                entry.Pid,
                entry.SessionId,
                entry.Cwd,
                entry.Name,
                entry.Status,
                entry.Entrypoint,
                DateTimeOffset.FromUnixTimeMilliseconds(entry.StartedAt),
                Moment(entry.UpdatedAt),
                Moment(entry.StatusUpdatedAt)));
        }

        return new SessionRegistrySnapshot(live, corpses, unreadable);
    }

    /// <summary>
    /// A timestamp an older Claude Code may not have written. Zero means absent rather than 1970, and
    /// a caller must be able to tell "not recorded" from a real moment.
    /// </summary>
    private static DateTimeOffset? Moment(long milliseconds) =>
        milliseconds > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds) : null;

    private bool IsAlive(SessionRegistryEntry entry)
    {
        string? actual = _probe.GetStartFileTime(entry.Pid);

        return actual is not null
            && !string.IsNullOrWhiteSpace(entry.ProcStart)
            && string.Equals(actual, entry.ProcStart, StringComparison.Ordinal);
    }

    /// <summary>How many times a file that is busy or half-written is read before it is given up on.</summary>
    public const int ReadAttempts = 3;

    private static readonly TimeSpan RetryPause = TimeSpan.FromMilliseconds(40);

    /// <summary>
    /// Claude Code rewrites an entry whenever its status changes, and a read that lands mid-write
    /// sees a locked or truncated file. One such read must not report the session gone - that is a
    /// death recorded against a session that ran on - so the file is tried again before it counts
    /// as unreadable.
    /// </summary>
    private static SessionRegistryEntry? TryRead(string file)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return JsonSerializer.Deserialize<SessionRegistryEntry>(File.ReadAllText(file), SerialiserOptions);
            }
            catch (JsonException exception) when (attempt == ReadAttempts)
            {
                TheseusLog.Warning("Session registry entry {Path} did not parse: {Reason}", file, exception.Message);

                return null;
            }
            catch (IOException exception) when (attempt == ReadAttempts)
            {
                TheseusLog.Debug("Session registry entry {Path} was busy: {Reason}", file, exception.Message);

                return null;
            }
            catch (Exception exception) when (exception is JsonException or IOException)
            {
                Thread.Sleep(RetryPause);
            }
        }
    }
}
