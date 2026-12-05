namespace Theseus.Model.Persistence;

/// <summary>The data folder's version: the number of the last migration applied to it.</summary>
/// <param name="SchemaVersion">The last migration applied; 0 before any.</param>
public sealed record DataVersion(int SchemaVersion);
