using System.IO.Compression;
using Theseus.Model.Persistence;

namespace Theseus.Tests.Persistence;

[TestFixture]
public class DataSnapshotsTests
{
    private string _data = string.Empty;
    private DateTime _now;

    [SetUp]
    public void SetUp()
    {
        _data = Path.Combine(Path.GetTempPath(), $"theseus-snapshots-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_data);
        _now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Local);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_data, recursive: true);

    [Test]
    public void Take_ZipsTheState_ButNotLogsInstallersOrEarlierSnapshots()
    {
        Write("board.json", "[1]");
        Write(@"owner-questions\q.json", "{}");
        Write(@"logs\theseus.log", "log");
        Write(@"updates\Theseus.msi", "msi");
        Snapshots().Take("start-up");

        string zip = Snapshots().Take("start-up")!;

        using ZipArchive archive = ZipFile.OpenRead(zip);
        Assert.That(archive.Entries.Select(entry => entry.FullName), Is.EquivalentTo(new[] { "board.json", "owner-questions/q.json" }));
    }

    [Test]
    public void Take_LeavesOutTheScratchFolder()
    {
        Write("board.json", "[1]");
        Write(@"scratch\builder\src\Login.cs", "code");

        Assert.That(Entries(Snapshots().Take("start-up")!), Is.EqualTo(new[] { "board.json" }));
    }

    [Test]
    public void Take_NeverFollowsIntoAGitWorktreeOrRepository_WhereverItIs()
    {
        Write("board.json", "[1]");
        Write(@"holdouts\project\.git\HEAD", "ref: refs/heads/main");
        Write(@"holdouts\project\scenarios\login.md", "scenario");
        Write(@"elsewhere\worktree\.git", "gitdir: <repo>/.git/worktrees/worktree");
        Write(@"elsewhere\worktree\src\Login.cs", "code");
        Write(@"elsewhere\notes.json", "{}");

        Assert.That(Entries(Snapshots().Take("start-up")!), Is.EquivalentTo(new[] { "board.json", "elsewhere/notes.json" }));
    }

    [Test]
    public void Take_PastItsTimeLimit_StopsAndLeavesNoZip()
    {
        Write("board.json", "[1]");
        using CancellationTokenSource expired = new();
        expired.Cancel();

        Assert.Multiple(() =>
        {
            Assert.That(Snapshots().Take("start-up", expired.Token), Is.Null);
            Assert.That(Directory.GetFiles(Snapshots().Folder), Is.Empty);
        });
    }

    [Test]
    public void Take_ReadsAFileAnotherWriterHoldsOpen()
    {
        Write("locks.json", "[]");
        using FileStream held = new(Path.Combine(_data, "locks.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        Assert.That(Snapshots().Take("start-up"), Is.Not.Null);
    }

    [Test]
    public void Take_KeepsOnlyTheNewestFourteen()
    {
        Write("board.json", "[1]");

        for (int day = 0; day < DataSnapshots.Kept + 3; day++)
        {
            _now = _now.AddDays(1);
            Snapshots().Take("start-up");
        }

        IReadOnlyList<DataSnapshot> kept = Snapshots().List();
        Assert.That(kept, Has.Count.EqualTo(DataSnapshots.Kept));
        Assert.That(kept[0].TakenLocal, Is.EqualTo(_now));
    }

    [Test]
    public void ARestoreAskedFor_IsAppliedAtTheNextStart_AndTheFolderAsItWasIsKeptToo()
    {
        Write("links.json", "[\"good\"]");
        DataSnapshots snapshots = Snapshots();
        snapshots.Take("start-up");
        Write("links.json", "[\"bad\"]");
        snapshots.RequestRestore(snapshots.List().Single());

        _now = _now.AddMinutes(5);
        string? said = Snapshots().ApplyPendingRestore();

        Assert.Multiple(() =>
        {
            Assert.That(said, Does.StartWith("Restored the data folder"));
            Assert.That(File.ReadAllText(Path.Combine(_data, "links.json")), Is.EqualTo("[\"good\"]"));
            Assert.That(Snapshots().List().Select(snapshot => snapshot.Why), Is.EqualTo(new[] { "restore", "start-up" }));
            Assert.That(Snapshots().ApplyPendingRestore(), Is.Null, "a restore is applied once");
        });
    }

    [Test]
    public void RestoringTheOldestKept_Works_AndItIsNotPrunedToMakeRoom()
    {
        Write("links.json", "[\"oldest\"]");

        for (int day = 0; day < DataSnapshots.Kept; day++)
        {
            Snapshots().Take("start-up");
            _now = _now.AddDays(1);
            Write("links.json", "[\"later\"]");
        }

        Snapshots().RequestRestore(Snapshots().List()[^1]);

        Assert.That(Snapshots().ApplyPendingRestore(), Does.StartWith("Restored"));
        Assert.That(File.ReadAllText(Path.Combine(_data, "links.json")), Is.EqualTo("[\"oldest\"]"));
    }

    [Test]
    public void ARestore_RemovesStateTheSnapshotDidNotHave()
    {
        Write("board.json", "[]");
        Snapshots().Take("start-up");
        Write("proposals.json", "[\"made later\"]");
        Snapshots().RequestRestore(Snapshots().List().Single());
        _now = _now.AddMinutes(1);

        Snapshots().ApplyPendingRestore();

        Assert.That(File.Exists(Path.Combine(_data, "proposals.json")), Is.False);
        Assert.That(File.Exists(Path.Combine(_data, "board.json")), Is.True);
    }

    [Test]
    public void ASnapshotThatFailsPartWay_LeavesNothingThatLooksLikeASnapshot()
    {
        Write("board.json", "[]");
        using FileStream held = new(Path.Combine(_data, "board.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.That(Snapshots().Take("start-up"), Is.Null);
        Assert.That(Directory.GetFiles(Snapshots().Folder), Is.Empty);
    }

    [Test]
    public void ApplyPendingRestore_DoesNothing_WhenNoneWasAskedFor()
    {
        Write("links.json", "[1]");

        Assert.That(Snapshots().ApplyPendingRestore(), Is.Null);
        Assert.That(Snapshots().List(), Is.Empty);
    }

    private DataSnapshots Snapshots() => new(_data, () => _now);

    private static IReadOnlyList<string> Entries(string zip)
    {
        using ZipArchive archive = ZipFile.OpenRead(zip);

        return [.. archive.Entries.Select(entry => entry.FullName)];
    }

    private void Write(string relative, string text)
    {
        string path = Path.Combine(_data, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
