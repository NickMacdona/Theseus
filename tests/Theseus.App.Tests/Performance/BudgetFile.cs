using System.Text.Json;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Performance;

/// <summary>
/// The checked-in baseline the budget tests compare against, beside this file. Each measure is kept in milliseconds and
/// in calibration units, its time divided by the calibration's on the same machine and run, so a slower machine, such
/// as a CI runner, is held to the same budget as the machine that recorded it.
/// </summary>
internal sealed record BudgetFile(string RecordedOn, string Machine, double CalibrationMilliseconds,
    Dictionary<string, BudgetEntry> Budgets)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>The baseline's path in the source tree.</summary>
    public static string SourcePath() => Path.Combine(new SourceTree().TestProject("Theseus.App.Tests"), "Performance", "budgets.json");

    /// <summary>Reads the baseline, or null when there is none yet.</summary>
    public static BudgetFile? Read() =>
        File.Exists(SourcePath()) ? JsonSerializer.Deserialize<BudgetFile>(File.ReadAllText(SourcePath()), Options) : null;

    /// <summary>Whether this machine recorded the baseline, so its times can be compared here.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsThisMachine => Machine == ThisMachine();

    /// <summary>This machine, as a hash of its name: the repository is public, and the name is nobody's business.</summary>
    public static string ThisMachine() => Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Environment.MachineName)))[..16];

    /// <summary>Writes this as the baseline.</summary>
    public void Write() => File.WriteAllText(SourcePath(), JsonSerializer.Serialize(this, Options) + Environment.NewLine);
}
