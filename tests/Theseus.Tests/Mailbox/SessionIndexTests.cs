using Theseus.Core.Mailbox;

namespace Theseus.Tests.Mailbox;

[TestFixture]
public class SessionIndexTests
{
    private const string SessionId = "11111111-2222-3333-4444-555555555555";

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private string _directory = string.Empty;
    private SessionIndex _index = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-index-{Guid.NewGuid():N}");
        _index = new SessionIndex(_directory);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Test]
    public void Find_ReturnsWhatWasWrittenForTheSession()
    {
        SessionIndexEntry entry = new(SessionId, "contact-forms", "launch-1", true, Now);

        _index.Write(entry);

        Assert.That(_index.Find(SessionId), Is.EqualTo(entry));
    }

    [Test]
    public void Find_IsNullBeforeAnythingWasWritten()
    {
        Assert.That(_index.Find(SessionId), Is.Null);
    }

    [TestCase(@"..\..\elsewhere")]
    [TestCase(null)]
    public void Find_IsNullForAnIdentifierThatIsNotASessionId(string? sessionId)
    {
        Assert.That(_index.Find(sessionId), Is.Null);
    }

    [Test]
    public void Write_ReplacesTheEntryForASession()
    {
        _index.Write(new SessionIndexEntry(SessionId, "contact-forms", null, false, Now));
        _index.Write(new SessionIndexEntry(SessionId, "another-card", null, false, Now));

        Assert.That(_index.Find(SessionId)!.CardKey, Is.EqualTo("another-card"));
    }

    [TestCase("not-a-session", "contact-forms")]
    [TestCase(SessionId, @"..\elsewhere")]
    public void Write_RefusesAnIdentifierThatCannotNameAFile(string sessionId, string cardKey)
    {
        Assert.That(() => _index.Write(new SessionIndexEntry(sessionId, cardKey, null, false, Now)),
            Throws.InvalidOperationException);
    }

    [Test]
    public void Sweep_RemovesOnlyEntriesOlderThanTheRetentionPeriod()
    {
        _index.Write(new SessionIndexEntry(SessionId, "contact-forms", null, false, Now));

        DateTimeOffset written = File.GetLastWriteTimeUtc(Directory.GetFiles(_directory).Single());

        Assert.Multiple(() =>
        {
            Assert.That(_index.Sweep(written + SessionIndex.Retention - TimeSpan.FromMinutes(1)), Is.Zero);
            Assert.That(_index.Sweep(written + SessionIndex.Retention + TimeSpan.FromMinutes(1)), Is.EqualTo(1));
            Assert.That(_index.Find(SessionId), Is.Null);
        });
    }
}
