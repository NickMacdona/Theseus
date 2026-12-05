using System.Text.Json;
using Theseus.Model.Abstractions;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;

namespace Theseus.Model.Persistence;

/// <summary>
/// One JSON object per line, appended and never rewritten. A line this build cannot read is skipped
/// rather than discarded, so an older or newer format costs history rather than the whole file.
/// An append that cannot reach the file in the end drops the line rather than the window: the log is a record of runs,
/// not the runs themselves.
/// </summary>
public sealed class RunLog : IRunLog
{
    private readonly JsonLinesLog<SessionRun> _log;
    private readonly Lock _gate = new();
    private (IReadOnlyList<string> Lines, IReadOnlyList<SessionRun> Runs)? _read;

    /// <summary>Creates a log over a <c>runs.jsonl</c> file.</summary>
    public RunLog(string path) => _log = new JsonLinesLog<SessionRun>(path);

    /// <summary>Where it is kept.</summary>
    public string FilePath => _log.FilePath;

    /// <inheritdoc />
    public void Append(SessionRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        _log.Append(run);
    }

    /// <inheritdoc />
    public void AppendEnd(RunEnd end)
    {
        ArgumentNullException.ThrowIfNull(end);

        _log.AppendOther(end);
    }

    /// <inheritdoc />
    public IReadOnlyList<SessionRun> Read()
    {
        IReadOnlyList<string> lines = _log.Lines();

        lock (_gate)
        {
            if (_read is { } read && ReferenceEquals(read.Lines, lines))
            {
                return read.Runs;
            }
        }

        List<SessionRun> runs = new List<SessionRun>();
        Dictionary<Guid, RunEnd> endings = new Dictionary<Guid, RunEnd>();

        foreach (string line in lines)
        {
            Take(line, runs, endings);
        }

        IReadOnlyList<SessionRun> applied = [.. runs.Select(run => Apply(run, endings))];

        lock (_gate)
        {
            _read = (lines, applied);
        }

        return applied;
    }

    /// <summary>
    /// Reads one line as whichever shape it is. The two are told apart by <c>runId</c>, which only an
    /// ending carries: a discriminator field written beside the data could contradict it, whereas a
    /// property that is either there or not cannot.
    /// </summary>
    private void Take(string line, List<SessionRun> runs, Dictionary<Guid, RunEnd> endings)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(line);

            if (document.RootElement.TryGetProperty("runId", out _))
            {
                if (JsonSerializer.Deserialize<RunEnd>(line, TheseusJson.Compact) is { } end)
                {
                    endings.TryAdd(end.RunId, end);
                }

                return;
            }

            if (JsonSerializer.Deserialize<SessionRun>(line, TheseusJson.Compact) is { Id: var id } run
                && id != Guid.Empty)
            {
                runs.Add(run);

                return;
            }

            TheseusLog.Warning("Skipped a line in {Path} that is neither a run nor an ending", FilePath);
        }
        catch (JsonException exception)
        {
            TheseusLog.Warning("Skipped an unreadable line in {Path}: {Reason}", FilePath, exception.Message);
        }
    }

    private static SessionRun Apply(SessionRun run, Dictionary<Guid, RunEnd> endings) =>
        endings.TryGetValue(run.Id, out RunEnd? end)
            ? run with { EndedUtc = end.EndedUtc, ExitCode = end.ExitCode, ExitReason = end.Reason }
            : run;
}
