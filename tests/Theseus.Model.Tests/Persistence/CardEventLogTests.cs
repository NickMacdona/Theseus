using Theseus.Model.Domain;
using Theseus.Model.Persistence;

namespace Theseus.Tests.Persistence;

[TestFixture]
public class CardEventLogTests
{
    private string _path = string.Empty;

    [SetUp]
    public void SetUp() => _path = Path.Combine(Path.GetTempPath(), $"theseus-card-events-{Guid.NewGuid():N}.jsonl");

    [TearDown]
    public void TearDown() => File.Delete(_path);

    [Test]
    public void For_ReadsALineWrittenBeforeEventsHadKinds_AsLegacy()
    {
        File.WriteAllText(_path, """{"atUtc":"2026-10-30T09:00:00+00:00","cardKey":"contact-forms","text":"Paused by Theseus"}""" + Environment.NewLine);

        CardEvent read = new CardEventLog(_path).For("contact-forms").Single();

        Assert.Multiple(() =>
        {
            Assert.That(read.Kind, Is.EqualTo(CardEventKind.Legacy));
            Assert.That(read.Text, Is.EqualTo("Paused by Theseus"));
        });
    }

    [Test]
    public void For_ReadsBackTheKindAnEventWasWrittenWith()
    {
        CardEventLog log = new CardEventLog(_path);

        log.Append(new CardEvent(DateTimeOffset.UnixEpoch, "contact-forms", "Breaker reset by the owner") { Kind = CardEventKind.BreakerReset });

        Assert.That(log.For("contact-forms").Single().Kind, Is.EqualTo(CardEventKind.BreakerReset));
    }
}
