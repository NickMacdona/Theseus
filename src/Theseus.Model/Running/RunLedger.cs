using Theseus.Model.Persistence;

namespace Theseus.Model.Running;

/// <summary>
/// <c>run-ledger.jsonl</c>: one JSON object per ended run, appended and never rewritten. A line this build cannot read is
/// skipped, so a damaged line costs one run's record, not the budgets. A record that cannot be written is an error the
/// caller is told of, because the budgets are counted from it.
/// </summary>
public sealed class RunLedger : IRunLedger
{
    private readonly JsonLinesLog<RunRecord> _log;

    /// <summary>Creates the ledger over a file.</summary>
    public RunLedger(string path) => _log = new JsonLinesLog<RunRecord>(path);

    /// <inheritdoc />
    public void Append(RunRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (!_log.Append(record))
        {
            throw new IOException($"Could not record the run in {_log.FilePath}.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<RunRecord> Read() => _log.Read();
}
