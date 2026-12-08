using Theseus.Core.Mailbox;

namespace Theseus.Tests.Mailbox;

[TestFixture]
public class IdleWakePolicyTests
{
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(5);

    [Test]
    public void Decide_WakesAnIdleSessionForAnInterruptWhenTheUserIsNotTyping()
    {
        Assert.That(Decide().Wake, Is.True);
    }

    [Test]
    public void Decide_LeavesANormalMessageQueued()
    {
        IdleWakeDecision decision = Decide(urgency: MessageUrgency.Normal);

        Assert.That(decision.Wake, Is.False);
        Assert.That(decision.Reason, Does.Contain("only an interrupt"));
    }

    [Test]
    public void Decide_NeverTypesIntoASessionWaitingOnItsUser()
    {
        IdleWakeDecision decision = Decide(status: "waiting", statusFor: TimeSpan.FromHours(1));

        Assert.That(decision.Wake, Is.False);
        Assert.That(decision.Reason, Does.Contain("waiting on its user"));
    }

    [TestCase("busy")]
    [TestCase(null)]
    [TestCase("")]
    public void Decide_LeavesASessionThatIsNotIdle(string? status)
    {
        Assert.That(Decide(status: status).Wake, Is.False);
    }

    [Test]
    public void Decide_WaitsUntilTheSessionHasBeenIdleForTwentySeconds()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Decide(statusFor: TimeSpan.FromSeconds(19.9)).Wake, Is.False);
            Assert.That(Decide(statusFor: TimeSpan.FromSeconds(20)).Wake, Is.True);
        });
    }

    [Test]
    public void Decide_LeavesTheMessageQueuedWhenHowLongItHasBeenIdleIsNotKnown()
    {
        Assert.That(IdleWakePolicy.Decide(MessageUrgency.Interrupt, "idle", null, TimeSpan.FromMinutes(1), Quiet).Wake, Is.False);
    }

    [Test]
    public void Decide_WaitsForTheUserToLeaveTheKeyboardAlone()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Decide(sinceUserInput: TimeSpan.FromSeconds(4.9)).Wake, Is.False);
            Assert.That(Decide(sinceUserInput: TimeSpan.FromSeconds(5)).Wake, Is.True);
            Assert.That(Decide(sinceUserInput: TimeSpan.FromSeconds(8), userQuiet: TimeSpan.FromSeconds(10)).Wake, Is.False);
        });
    }

    [Test]
    public void Decide_TreatsTheStatusWithoutRegardToCase()
    {
        Assert.That(Decide(status: "Idle").Wake, Is.True);
        Assert.That(Decide(status: "WAITING").Wake, Is.False);
    }

    private static IdleWakeDecision Decide(
        MessageUrgency urgency = MessageUrgency.Interrupt,
        string? status = "idle",
        TimeSpan? statusFor = null,
        TimeSpan? sinceUserInput = null,
        TimeSpan? userQuiet = null) =>
        IdleWakePolicy.Decide(urgency, status, statusFor ?? TimeSpan.FromSeconds(30),
            sinceUserInput ?? TimeSpan.FromMinutes(1), userQuiet ?? Quiet);
}
