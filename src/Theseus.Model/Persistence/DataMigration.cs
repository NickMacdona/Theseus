namespace Theseus.Model.Persistence;

/// <summary>
/// One numbered change to the data folder's shape. It must be safe to run again, because a start interrupted after it ran
/// and before its number was recorded runs it again.
/// </summary>
/// <param name="Number">Its place in the order, from 1.</param>
/// <param name="Name">What it does, for the log.</param>
/// <param name="Apply">Makes the change, or does nothing when it is made already.</param>
public sealed record DataMigration(int Number, string Name, Action Apply);
