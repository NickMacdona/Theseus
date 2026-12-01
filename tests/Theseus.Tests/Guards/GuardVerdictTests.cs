using Theseus.Core.Guards;

namespace Theseus.Tests.Guards;

/// <summary>A guard's verdict is the hook's <c>permissionDecision</c>, not a word found somewhere in its output.</summary>
[TestFixture]
public class GuardVerdictTests
{
    [Test]
    public void AReasonQuotingDeny_InsideAnAllowVerdict_ReadsAsAllow()
    {
        const string output = """{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"allow","permissionDecisionReason":"Not \"deny\": a unit test run."}}""";

        Assert.That(GuardVerdict.Parse(output).Decision, Is.EqualTo(GuardVerdict.Allow));
    }

    [Test]
    public void ADenyVerdict_ReadsAsDeny()
    {
        const string output = """{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"deny","permissionDecisionReason":"Use the lock."}}""";

        Assert.That(GuardVerdict.Parse(output).Decision, Is.EqualTo(GuardVerdict.Deny));
    }

    [Test]
    public void AnAskVerdict_ReadsAsAsk()
    {
        const string output = """{"hookSpecificOutput":{"permissionDecision":"ask","permissionDecisionReason":"A branch is deleted."}}""";

        Assert.That(GuardVerdict.Parse(output).Decision, Is.EqualTo(GuardVerdict.Ask));
    }

    [Test]
    public void NoOutput_ReadsAsAllow_BecauseTheGuardDecidedNothing()
    {
        Assert.That(GuardVerdict.Parse(string.Empty).Decision, Is.EqualTo(GuardVerdict.Allow));
    }

    [Test]
    public void TextThatIsNotJson_ButMentionsDeny_ReadsAsAllow()
    {
        Assert.That(GuardVerdict.Parse("would \"deny\" this if it could").Decision, Is.EqualTo(GuardVerdict.Allow));
    }
}
