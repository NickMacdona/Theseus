namespace Theseus.Tests.Performance;

/// <summary>
/// One measure's baseline: its fastest time when recorded, its time in calibration units, and the bytes one run
/// allocated. A measure fails when it is more than 20% over either the units or the bytes (architecture remediation
/// R0.4, 2026-12-01).
/// </summary>
internal sealed record BudgetEntry(double Milliseconds, double Units, long AllocatedKilobytes)
{
    /// <summary>A measure may be this much slower, or allocate this much more, than its baseline before it fails.</summary>
    public const double Regression = 1.2;

    /// <summary>Allowed on top of the bytes, so a measure that allocates almost nothing does not fail on a buffer.</summary>
    public const long SlackKilobytes = 64;

    /// <summary>The most calibration units a run may take.</summary>
    public double AllowedUnits => Units * Regression;

    /// <summary>The most a run may allocate.</summary>
    public long AllowedKilobytes => (long)Math.Ceiling(AllocatedKilobytes * Regression) + SlackKilobytes;
}
