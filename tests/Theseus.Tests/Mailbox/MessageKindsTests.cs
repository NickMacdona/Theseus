using Theseus.Core.Mailbox;

namespace Theseus.Tests.Mailbox;

[TestFixture]
public class MessageKindsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public void Constructor_RegistersStopAsAKindThatBlocksTheTurnEndAndStaysOutOfMidTurnAndSessionStart()
    {
        MessageKindInfo stop = new MessageKinds().Require(MessageKinds.Stop);

        Assert.That(stop, Is.EqualTo(new MessageKindInfo("stop", MessageUrgency.Interrupt, DeliverMidTurn: false,
            BlocksTurnEnd: true, DeliverOnSessionStart: false)));
    }

    [Test]
    public void Require_ThrowsNamingTheKindNobodyRegistered()
    {
        Assert.That(() => new MessageKinds().Require("sample.note"),
            Throws.InvalidOperationException.With.Message.Contains("sample.note"));
    }

    [Test]
    public void Register_AcceptsTheSameKindTwiceWhenItsRulesAreTheSame()
    {
        MessageKinds kinds = new();
        MessageKindInfo note = new("sample.note", MessageUrgency.Normal, DeliverMidTurn: true);

        kinds.Register(note);
        kinds.Register(note with { });

        Assert.That(kinds.All.Select(kind => kind.Kind), Is.EqualTo(new[] { "sample.note", "stop" }));
    }

    [Test]
    public void Register_RefusesAKindAlreadyRegisteredWithDifferentRules()
    {
        MessageKinds kinds = new();
        kinds.Register(new MessageKindInfo("sample.note", MessageUrgency.Normal, DeliverMidTurn: true));

        Assert.That(() => kinds.Register(new MessageKindInfo("sample.note", MessageUrgency.Interrupt, DeliverMidTurn: true)),
            Throws.InvalidOperationException);
    }

    [TestCase("")]
    [TestCase("Sample Note")]
    [TestCase("a/b")]
    public void Register_RefusesANameThatIsNotAKindName(string name)
    {
        Assert.That(() => new MessageKinds().Register(new MessageKindInfo(name, MessageUrgency.Normal, DeliverMidTurn: false)),
            Throws.ArgumentException);
    }

    [Test]
    public void Create_GivesTheMessageItsKindsUrgencyAFreshIdAndAnExpiry()
    {
        MessageKinds kinds = new();

        SessionMessage first = kinds.Create("contact-forms", null, MessageKinds.Stop, "Stop.", Now, TimeSpan.FromHours(4));
        SessionMessage second = kinds.Create("contact-forms", null, MessageKinds.Stop, "Stop.", Now);

        Assert.Multiple(() =>
        {
            Assert.That(first.Urgency, Is.EqualTo(MessageUrgency.Interrupt));
            Assert.That(first.ExpiresUtc, Is.EqualTo(Now.AddHours(4)));
            Assert.That(second.ExpiresUtc, Is.Null);
            Assert.That(first.Id, Is.Not.EqualTo(second.Id));
            Assert.That(MailboxPath.IsToken(first.Id), Is.True);
        });
    }
}
