namespace Theseus.Model.Persistence;

/// <summary>
/// Brings the data folder up to this build's version at start-up, before any store the migrations touch is read for the
/// board. Migrations run in order and the version is recorded after each, so a start interrupted part way carries on
/// where it stopped. The data folder is zipped before this runs, by the start-up snapshot. A folder at a version this
/// build does not know is left as it is.
/// </summary>
public sealed class MigrationRunner
{
    private readonly JsonDocumentStore<DataVersion> _version;
    private readonly IReadOnlyList<DataMigration> _migrations;

    /// <summary>Over the file that records the version, with this build's migrations.</summary>
    public MigrationRunner(JsonDocumentStore<DataVersion> version, IReadOnlyList<DataMigration> migrations)
    {
        ArgumentNullException.ThrowIfNull(migrations);

        _version = version;
        _migrations = [.. migrations.OrderBy(migration => migration.Number)];
    }

    /// <summary>The version this build brings a data folder to.</summary>
    public int Latest => _migrations.Count == 0 ? 0 : _migrations[^1].Number;

    /// <summary>
    /// Applies every migration the folder has not had, telling <paramref name="applying"/> of each before it runs; the
    /// version the folder is at afterwards.
    /// </summary>
    public int Run(Action<DataMigration>? applying = null)
    {
        int reached = _version.Load()?.SchemaVersion ?? 0;

        if (reached > Latest)
        {
            return reached;
        }

        foreach (DataMigration migration in _migrations.Where(migration => migration.Number > reached))
        {
            applying?.Invoke(migration);
            migration.Apply();
            reached = migration.Number;
            _version.Save(new DataVersion(reached));
        }

        return reached;
    }
}
