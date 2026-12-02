using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Persistence;

namespace Theseus.Tests.ViewModels;

/// <summary>Options › Advanced, Restore from snapshot.</summary>
[TestFixture]
public class SnapshotsViewModelTests
{
    private string _data = string.Empty;
    private int _restarts;
    private bool _answer;

    [SetUp]
    public void SetUp()
    {
        _data = Path.Combine(Path.GetTempPath(), $"theseus-snapshot-options-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_data);
        File.WriteAllText(Path.Combine(_data, "board.json"), "[]");
        new DataSnapshots(_data).Take("start-up");
        _restarts = 0;
        _answer = true;
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_data, recursive: true);

    [Test]
    public void Load_ListsTheSnapshots_NewestChosen()
    {
        SnapshotsViewModel options = Options();

        options.Load();

        Assert.That(options.Chosen, Is.EqualTo(options.All[0]));
        Assert.That(options.Described, Does.StartWith("1 kept in"));
    }

    [Test]
    public void Restore_AsksFirst_ThenLeavesTheRestoreForTheNextStart_AndRestarts()
    {
        SnapshotsViewModel options = Options();
        options.Load();

        options.RestoreCommand.Execute(null);

        Assert.That(_restarts, Is.EqualTo(1));
        Assert.That(new DataSnapshots(_data).ApplyPendingRestore(), Does.StartWith("Restored"));
    }

    [Test]
    public void Restore_DoesNothing_WhenTheOwnerSaysNo()
    {
        SnapshotsViewModel options = Options();
        options.Load();
        _answer = false;

        options.RestoreCommand.Execute(null);

        Assert.That(_restarts, Is.Zero);
        Assert.That(new DataSnapshots(_data).ApplyPendingRestore(), Is.Null);
    }

    [Test]
    public void TheRestartHelper_WaitsForThisTheseus_ThenStartsItAgain_WithThePathQuoted()
    {
        string script = new TheseusRestart().Script(@"C:\Program Files\O'Brien\Theseus.exe", 4242);

        Assert.That(script, Does.Contain("Wait-Process -Id 4242"));
        Assert.That(script, Does.Contain(@"Start-Process -FilePath 'C:\Program Files\O''Brien\Theseus.exe'"));
    }

    private SnapshotsViewModel Options() => new(new DataSnapshots(_data), (_, _, _) => _answer, () => _restarts++);
}
