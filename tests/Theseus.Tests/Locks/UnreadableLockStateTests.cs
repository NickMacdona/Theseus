using Theseus.Core.Locks;
using Theseus.Core.Persistence;
using Theseus.Tests.Duties;

namespace Theseus.Tests.Locks;

/// <summary>An unreadable <c>locks.json</c> fails closed: nothing is granted until the owner releases every unknown hold.</summary>
[TestFixture]
public class UnreadableLockStateTests
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private string _directory = string.Empty;
    private string _path = string.Empty;
    private DutyTestClock _clock = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-unreadable-locks-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "locks.json");
        _clock = new DutyTestClock(Nine);
        File.WriteAllText(_path, "[ { \"Token\": ");
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void CorruptThenStart_GrantsNothing_UntilEveryUnknownHoldIsReleased()
    {
        LockBook book = Open();

        Assert.That(Ask(book).Status, Is.EqualTo(LockStatus.Waiting));

        foreach (LockTicket held in book.Snapshot().Where(ticket => ticket.Who == LockBook.Unknown))
        {
            book.ForceReleaseTicket(held.Token);
        }

        Assert.That(Ask(book).Status, Is.EqualTo(LockStatus.Granted));
    }

    [Test]
    public void EveryNamedResource_IsHeldByUnknown()
    {
        LockBook book = Open();

        Assert.That(book.Snapshot().Where(ticket => ticket.Who == LockBook.Unknown).Select(ticket => ticket.Lock),
            Is.EquivalentTo(ResourceTable.Default.Rules.Select(rule => rule.Name).Where(name => !name.EndsWith('*'))));
    }

    [Test]
    public void AnUnknownHold_NeverEndsByItself_NotEvenAcrossARestart()
    {
        LockBook book = Open();
        Ask(book);
        _clock.UtcNow += TimeSpan.FromHours(3);
        book.Sweep();

        LockBook reopened = Open();
        reopened.Sweep();

        Assert.That(reopened.Snapshot().Count(ticket => ticket.Who == LockBook.Unknown),
            Is.EqualTo(book.Snapshot().Count(ticket => ticket.Who == LockBook.Unknown)).And.GreaterThan(0));
    }

    [Test]
    public void TheUnreadableFile_IsKeptAside_BeforeTheBookSavesAgain()
    {
        LockBook book = Open();

        Ask(book);

        Assert.That(Directory.GetFiles(_directory, "locks.json.unreadable-*").Select(File.ReadAllText),
            Is.EqualTo(new[] { "[ { \"Token\": " }));
    }

    [Test]
    public void TheLastGoodBackup_SurvivesTheFirstSaveAfterTheStateWasFoundUnreadable()
    {
        File.Delete(_path);
        LockStateStore good = new(_path);
        good.Save([]);
        good.Save([]);
        string backup = File.ReadAllText(AtomicFile.BackupOf(_path));
        File.WriteAllText(_path, "[ { \"Token\": ");

        Ask(Open());

        Assert.That(File.ReadAllText(AtomicFile.BackupOf(_path)), Is.EqualTo(backup));
    }

    private static LockAnswer Ask(LockBook book) =>
        book.Request(new LockRequest(LockNames.Tests, "A test run", "PersistenceTests", HoldMode.Process, @"C:\dev\work"));

    private LockBook Open() =>
        new(new LockStateStore(_path, new StoreHealth()), new LockHistory(Path.Combine(_directory, "locks-history.jsonl")),
            new NoOneAlive(), _clock);

    private sealed class NoOneAlive : ILockLiveness
    {
        public string? StartOf(int processId) => null;

        public bool IsSessionAlive(string sessionId) => false;
    }
}
