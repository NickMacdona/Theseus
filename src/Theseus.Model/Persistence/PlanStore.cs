using System.Text.Json;
using Theseus.Model.Abstractions;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;

namespace Theseus.Model.Persistence;

/// <inheritdoc />
public sealed class PlanStore : ISessionPlanFiles
{
    private readonly string _directory;
    private readonly Dictionary<string, SessionPlan> _lastGood = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    /// <summary>Creates a store over a directory of plan files.</summary>
    /// <param name="directory">The directory holding <c>&lt;key&gt;.json</c> files.</param>
    public PlanStore(string directory) => _directory = directory;

    /// <inheritdoc />
    public IReadOnlyList<string> Keys()
    {
        if (!Directory.Exists(_directory))
        {
            return [];
        }

        return Directory.EnumerateFiles(_directory, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(key => !string.IsNullOrEmpty(key))
            .Select(key => key!)
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <inheritdoc />
    public string PathFor(string key) => Path.Combine(_directory, $"{key}.json");

    /// <summary>
    /// Reads a plan once. A plan caught half-written by its session, or otherwise unusable while its file is there, reads
    /// as the last good plan read from it, so the next pass reads it again rather than this one waiting; a plan whose file
    /// has gone reads as absent.
    /// </summary>
    public SessionPlan? TryRead(string key)
    {
        string path = PathFor(key);
        string? text = AtomicFile.TryReadAllText(path);

        if (text is null && !File.Exists(path))
        {
            lock (_gate)
            {
                _lastGood.Remove(key);
            }

            return null;
        }

        if (text is not null && Parsed(key, text) is { } plan)
        {
            lock (_gate)
            {
                _lastGood[key] = plan;
            }

            return plan;
        }

        lock (_gate)
        {
            return _lastGood.GetValueOrDefault(key);
        }
    }

    /// <inheritdoc />
    public void Write(string key, SessionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        AtomicFile.WriteAllText(PathFor(key), JsonSerializer.Serialize(plan, TheseusJson.Readable));
    }

    /// <inheritdoc />
    public void Delete(string key)
    {
        try
        {
            File.Delete(PathFor(key));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Warning(exception, "Plan {Key} could not be deleted", key);
        }
    }

    private static bool IsUsable(SessionPlan plan) =>
        !string.IsNullOrWhiteSpace(plan.Prompt)
        && !string.IsNullOrWhiteSpace(plan.Cwd)
        && !string.IsNullOrWhiteSpace(plan.WrittenAt);

    private static SessionPlan? Parsed(string key, string text)
    {
        SessionPlan? plan;

        try
        {
            plan = JsonSerializer.Deserialize<SessionPlan>(text, TheseusJson.Readable);
        }
        catch (JsonException exception)
        {
            TheseusLog.Warning("Plan {Key} did not parse: {Reason}", key, exception.Message);

            return null;
        }

        if (plan is not null && !IsUsable(plan))
        {
            TheseusLog.Warning("Plan {Key} is missing a prompt, working directory or timestamp, so it is being ignored", key);

            return null;
        }

        return plan;
    }
}
