using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>What the method's hooks run, and when.</summary>
[TestFixture]
public class MethodHooksTests
{
    [Test]
    public void TheSessionStart_PutsTheRulesAndTheLadderIn()
    {
        (_, IReadOnlyList<HookEntry> hooks) = new MethodHooks().Read(MethodFixtures.RepoFile("plugin/hooks/hooks.json"));

        Assert.That(hooks.Where(hook => hook.When == "SessionStart").Select(hook => $"{hook.Script} {hook.Arguments}"),
            Is.SupersetOf(new[] { "plugin/scripts/session-rules.js standing", "plugin/scripts/session-rules.js ladder" }));
    }

    [Test]
    public void EveryToolCall_RunsTheGuards_AndAFailureStopsIt()
    {
        (_, IReadOnlyList<HookEntry> hooks) = new MethodHooks().Read(MethodFixtures.RepoFile("plugin/hooks/hooks.json"));
        List<HookEntry> before = [.. hooks.Where(hook => hook.When == "PreToolUse")];

        Assert.Multiple(() =>
        {
            Assert.That(before.Select(hook => hook.Script), Is.EqualTo(new[] { "tools/guards/trunk-guard.js", "tools/holdout/holdout-guard.js" }));
            Assert.That(before.All(hook => hook.Blocks), Is.True);
            Assert.That(before[0].WhenWords, Is.EqualTo("Before every tool call"));
        });
    }

    [Test]
    public void AFileThatIsNotJson_IsRefused()
    {
        Assert.Throws<MethodFormatException>(() => new MethodHooks().Read(new MethodFile("plugin/hooks/hooks.json", "{ not json")));
    }
}
