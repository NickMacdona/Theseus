using Theseus.Model.Persistence;

namespace Theseus.Tests.Persistence;

[TestFixture]
public class MigrationRunnerTests
{
    private string _directory = string.Empty;
    private string _path = string.Empty;
    private List<int> _ran = [];

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-migrations-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "schema.json");
        _ran = [];
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void ANewFolder_RunsEveryMigration_InOrder_AndRecordsTheLast()
    {
        Assert.That(Runner(Migration(2), Migration(1)).Run(), Is.EqualTo(2));

        Assert.That(_ran, Is.EqualTo(new[] { 1, 2 }));
        Assert.That(Version().Load(), Is.EqualTo(new DataVersion(2)));
    }

    [Test]
    public void AMigratedFolder_RunsNothingAgain()
    {
        Runner(Migration(1), Migration(2)).Run();
        _ran.Clear();

        Runner(Migration(1), Migration(2)).Run();

        Assert.That(_ran, Is.Empty);
    }

    [Test]
    public void AStartInterruptedPartWay_CarriesOnFromTheLastMigrationRecorded()
    {
        DataMigration failing = new(2, "fails", () => throw new IOException("the disk went away"));

        Assert.That(() => Runner(Migration(1), failing).Run(), Throws.InstanceOf<IOException>());
        _ran.Clear();
        Runner(Migration(1), Migration(2)).Run();

        Assert.That(_ran, Is.EqualTo(new[] { 2 }));
    }

    [Test]
    public void AFolderNewerThanTheBuild_IsLeftAsItIs()
    {
        Version().Save(new DataVersion(9));

        Assert.That(Runner(Migration(1)).Run(), Is.EqualTo(9));
        Assert.That(_ran, Is.Empty);
    }

    [Test]
    public void TheCaller_IsToldOfEachMigration_BeforeItRuns()
    {
        List<string> told = [];

        Runner(Migration(1)).Run(migration => told.Add($"{migration.Number}, ran {_ran.Count}"));

        Assert.That(told, Is.EqualTo(new[] { "1, ran 0" }));
    }

    private MigrationRunner Runner(params DataMigration[] migrations) => new(Version(), migrations);

    private JsonDocumentStore<DataVersion> Version() => new(_path, "the version", StoreFailureMode.ReadOnly);

    private DataMigration Migration(int number) => new(number, $"migration {number}", () => _ran.Add(number));
}
