using System.Collections.Concurrent;
using Theseus.Model.Abstractions;
using Theseus.Model.Diagnostics;

namespace Theseus.Model.Sessions;

/// <summary>
/// Reads the journal of the workflow a session is running.
///
/// A run's summary is written only once it ends, so it says nothing about a run under way. The
/// journal beside it is appended as agents are dispatched and as they return, which is what makes a
/// live run legible at all. Counting its lines is enough and avoids parsing a file being written to.
/// </summary>
public sealed class WorkflowActivityReader : IWorkflowActivityReader
{
    private const string StartedMarker = "\"type\":\"started\"";
    private const string ResultMarker = "\"type\":\"result\"";

    private readonly string _projects;
    private readonly ConcurrentDictionary<string, string> _projectOfSession = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (long Length, DateTime Written, WorkflowActivity? Activity)> _counted =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates a reader over the projects directory.</summary>
    public WorkflowActivityReader(string projects) => _projects = projects;

    /// <inheritdoc />
    public WorkflowActivity? Read(string? sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || Locate(sessionId) is not { } runs)
        {
            return null;
        }

        try
        {
            return Directory.EnumerateDirectories(runs)
                .Select(Journal)
                .OfType<FileInfo>()
                .OrderByDescending(journal => journal.LastWriteTimeUtc)
                .Select(CountOnce)
                .FirstOrDefault();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Debug("Could not read the workflow journals at {Path}: {Reason}", runs, exception.Message);

            return null;
        }
    }

    private string? Locate(string sessionId)
    {
        try
        {
            if (ProjectOf(sessionId) is not { } project)
            {
                return null;
            }

            string runs = Path.Combine(project, sessionId, "subagents", "workflows");

            return Directory.Exists(runs) ? runs : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // A session's transcript stays in the one project folder, so it is looked for among them all only once.
    private string? ProjectOf(string sessionId)
    {
        if (_projectOfSession.TryGetValue(sessionId, out string? known))
        {
            return known;
        }

        if (!Directory.Exists(_projects))
        {
            return null;
        }

        string? found = Directory.EnumerateDirectories(_projects).FirstOrDefault(project =>
            File.Exists(Path.Combine(project, $"{sessionId}.jsonl")) || Directory.Exists(Path.Combine(project, sessionId)));

        if (found is not null)
        {
            _projectOfSession[sessionId] = found;
        }

        return found;
    }

    private static FileInfo? Journal(string runDirectory)
    {
        FileInfo journal = new FileInfo(Path.Combine(runDirectory, "journal.jsonl"));

        return journal.Exists ? journal : null;
    }

    private WorkflowActivity? CountOnce(FileInfo journal)
    {
        if (_counted.TryGetValue(journal.FullName, out (long Length, DateTime Written, WorkflowActivity? Activity) counted)
            && counted.Length == journal.Length && counted.Written == journal.LastWriteTimeUtc)
        {
            return counted.Activity;
        }

        WorkflowActivity? activity = Count(journal);
        _counted[journal.FullName] = (journal.Length, journal.LastWriteTimeUtc, activity);

        return activity;
    }

    private static WorkflowActivity? Count(FileInfo journal)
    {
        int started = 0;
        int finished = 0;

        try
        {
            using FileStream stream = new FileStream(journal.FullName, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new StreamReader(stream);

            while (reader.ReadLine() is { } line)
            {
                if (line.Contains(StartedMarker, StringComparison.Ordinal))
                {
                    started++;
                }
                else if (line.Contains(ResultMarker, StringComparison.Ordinal))
                {
                    finished++;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TheseusLog.Debug("Could not count the workflow journal {Path}: {Reason}",
                journal.FullName, exception.Message);

            return null;
        }

        if (started == 0)
        {
            return null;
        }

        string runId = Path.GetFileName(Path.GetDirectoryName(journal.FullName))!;

        return new WorkflowActivity(runId, started, finished, journal.LastWriteTimeUtc, HasSummary(journal, runId));
    }

    /// <summary>
    /// Whether the run wrote the summary it writes when it ends. The summary sits beside the
    /// session's transcript rather than with the journal, so a finished run is legible from either.
    /// </summary>
    private static bool HasSummary(FileInfo journal, string runId)
    {
        DirectoryInfo? session = journal.Directory?.Parent?.Parent?.Parent;

        return session is not null && File.Exists(Path.Combine(session.FullName, "workflows", $"{runId}.json"));
    }
}
