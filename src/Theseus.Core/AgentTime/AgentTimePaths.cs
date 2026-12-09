namespace Theseus.Core.AgentTime;

/// <summary>Where the Time feature reads and writes under the data folder.</summary>
public sealed record AgentTimePaths(string DataDirectory)
{
    /// <summary>
    /// Written by whatever records the machine sleeping, one <c>{"start":"...","end":"..."}</c> per
    /// line, both ISO 8601 UTC. This feature only reads it.
    /// </summary>
    public string SleepFile => Path.Combine(DataDirectory, "power", "sleep.jsonl");

    public string ExportsDirectory => Path.Combine(DataDirectory, "time", "exports");

    public string ExportLedgerFile => Path.Combine(DataDirectory, "time", "exports.json");
}
