using Theseus.App.ViewModels;
using Theseus.Core.Persistence;

namespace Theseus.Tests.ViewModels;

/// <summary>The board's notice for an unreadable store, and the owner's ways out of it.</summary>
[TestFixture]
public class StoreHealthViewModelTests
{
    private const string Bad = "{ not json";

    private string _directory = string.Empty;
    private StoreHealth _health = null!;
    private int _restarts;
    private bool _answer;
    private string? _said;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-health-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _health = new StoreHealth();
        _restarts = 0;
        _answer = true;
        _said = null;
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void TheNotice_ShowsOnlyWhileAStoreHasAProblem_InPlainWords()
    {
        StoreHealthViewModel notice = Notice();
        Assert.That(notice.IsShown, Is.False);

        Unreadable("links.json", "the links between cards", withBackup: false);

        Assert.That(notice.IsShown, Is.True);
        Assert.That(notice.Summary, Does.StartWith("The links between cards could not be read"));
    }

    [Test]
    public void RestoreBackup_PutsTheLastGoodVersionBack_AndRestarts()
    {
        StoreHealthViewModel notice = Notice();
        string path = Unreadable("links.json", "the links between cards", withBackup: true);

        notice.RestoreCommand.Execute(null);

        Assert.That((File.ReadAllText(path), _restarts), Is.EqualTo(("[1]", 1)));
    }

    [Test]
    public void RestoreBackup_IsNotOffered_WithoutABackupThatParses()
    {
        StoreHealthViewModel notice = Notice();
        Unreadable("links.json", "the links between cards", withBackup: false);

        Assert.That(notice.RestoreCommand.CanExecute(null), Is.False);
    }

    [Test]
    public void StartEmpty_DoesNothing_WhenTheOwnerSaysNo()
    {
        StoreHealthViewModel notice = Notice();
        string path = Unreadable("links.json", "the links between cards", withBackup: false);
        _answer = false;

        notice.StartEmptyCommand.Execute(null);

        Assert.That((File.ReadAllText(path), _restarts), Is.EqualTo((Bad, 0)));
    }

    [Test]
    public void StartEmpty_KeepsTheBadFileAside_AndRestarts()
    {
        StoreHealthViewModel notice = Notice();
        string path = Unreadable("links.json", "the links between cards", withBackup: false);

        notice.StartEmptyCommand.Execute(null);

        Assert.That((File.Exists(path), _restarts), Is.EqualTo((false, 1)));
        Assert.That(Directory.GetFiles(_directory, "links.json.set-aside-*"), Has.Length.EqualTo(1));
    }

    [Test]
    public void AWayOutThatFails_IsSaid_AndTheseusDoesNotRestart()
    {
        StoreHealthViewModel notice = Notice();
        string path = Unreadable("links.json", "the links between cards", withBackup: false);
        using FileStream held = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        notice.StartEmptyCommand.Execute(null);

        Assert.That(_restarts, Is.Zero);
        Assert.That(_said, Does.StartWith("The links between cards could not be set aside"));
    }

    [Test]
    public void AnUnreadableLockState_IsShown_ButOffersNoWayOutHere_BecauseItIsClearedFromLocks()
    {
        StoreHealthViewModel notice = Notice();
        string path = Path.Combine(_directory, "locks.json");
        File.WriteAllText(path, Bad);
        new GuardedFile(path, "the lock state", StoreFailureMode.FailClosed, _health).Open(text => text.Length > 100 ? text : null);

        Assert.That(notice.IsShown, Is.True);
        Assert.That(notice.HasRecoverable, Is.False);
        Assert.That(notice.Summary, Does.Contain("held by \"unknown\" until you release it in Locks"));
    }

    private StoreHealthViewModel Notice() =>
        new(_health, action => action(), (_, _, _) => _answer, () => _restarts++, text => _said = text);

    private string Unreadable(string name, string what, bool withBackup)
    {
        string path = Path.Combine(_directory, name);

        if (withBackup)
        {
            File.WriteAllText(AtomicFile.BackupOf(path), "[1]");
        }

        File.WriteAllText(path, Bad);
        new GuardedFile(path, what, StoreFailureMode.ReadOnly, _health)
            .Open(text => System.Text.Json.JsonSerializer.Deserialize<List<int>>(text));

        return path;
    }
}
