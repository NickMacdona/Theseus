using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Theseus.Tests.Performance;

/// <summary>
/// The checked-in baseline the budget tests compare against, beside this file. Each measure is kept in milliseconds and
/// in calibration units, its time divided by the calibration's on the same machine and run, so a slower machine, such
/// as a CI runner, is held to the same budget as the machine that recorded it.
/// </summary>
internal sealed record BudgetFile(string RecordedOn, double CalibrationMilliseconds, Dictionary<string, BudgetEntry> Budgets)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>The baseline's path in the source tree.</summary>
    public static string SourcePath([CallerFilePath] string thisFile = "") =>
        Path.Combine(Path.GetDirectoryName(thisFile)!, "budgets.json");

    /// <summary>Reads the baseline, or null when there is none yet.</summary>
    public static BudgetFile? Read() =>
        File.Exists(SourcePath()) ? JsonSerializer.Deserialize<BudgetFile>(File.ReadAllText(SourcePath()), Options) : null;

    /// <summary>Writes this as the baseline.</summary>
    public void Write() => File.WriteAllText(SourcePath(), JsonSerializer.Serialize(this, Options) + Environment.NewLine);
}
