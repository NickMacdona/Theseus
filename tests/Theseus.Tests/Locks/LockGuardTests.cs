using System.Text.Json.Nodes;
using Theseus.Core.Abstractions;
using Theseus.Core.Launching;
using Theseus.Core.Locks;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Stopping;

namespace Theseus.Tests.Locks;

/// <summary>The hook's guard mode, run as the hook runs it but in this process, over real lock files.</summary>
[TestFixture]
public class LockGuardTests
{
    private const string Matching = "docker compose -f sample.yml up -d";

    private LockBed _bed = null!;
    private Dictionary<string, string?> _variables = null!;

    private DateTimeOffset Now => _bed.Clock.UtcNow;

    [SetUp]
    public void SetUp()
    {
        _bed = new LockBed();
        _variables = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            [TheseusPaths.DataVariable] = _bed.DataDirectory,
            [LaunchComposer.CardVariable] = LockBed.CardB.Key,
        };
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Guard_AllowsTheHoldingCard()
    {
        await _bed.Service.ClaimAsync(LockBed.Stack, LockBed.CardB, null, CancellationToken.None);

        Assert.That(Guard(Matching), Is.EqualTo(StopHookDelivery.Silent));
    }

    [Test]
    public async Task Guard_DeniesAnotherCardNamingTheHolderAndSince()
    {
        _bed.Clock.UtcNow = new DateTimeOffset(2030, 1, 2, 14, 2, 0, TimeSpan.Zero);
        await _bed.Service.ClaimAsync(LockBed.Stack, LockBed.CardA, null, CancellationToken.None);

        StopHookDelivery delivery = Guard(Matching);

        Assert.Multiple(() =>
        {
            Assert.That(delivery.ExitCode, Is.Zero);
            Assert.That(Reason(delivery), Is.EqualTo(
                $"Lock sample-stack is held by card \"Card A\" (card-a) since {LockText.When(Now, Now, TimeZoneInfo.Local)}; this card does not hold it."));
        });
    }

    [Test]
    public void Guard_DeniesAFreeLockTheCardHasNotClaimed()
    {
        Assert.That(Reason(Guard(Matching)), Is.EqualTo("Lock sample-stack is free; this card has not claimed it."));
    }

    [Test]
    public void Guard_IsSilentForACommandThatTouchesNoLock()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Guard("git status"), Is.EqualTo(StopHookDelivery.Silent));
            Assert.That(File.Exists(Path.Combine(_bed.DataDirectory, "logs", "hook-errors.log")), Is.False);
        });
    }

    [Test]
    public void Guard_MatchesPatternsIgnoringCase()
    {
        Assert.That(Reason(Guard("echo && SAMPLE-STACK-RESET --all")), Does.StartWith("Lock sample-stack is free"));
    }

    [Test]
    public void Guard_DeniesASessionThatIsNotACardOfThisBoard()
    {
        _variables.Remove(LaunchComposer.CardVariable);

        Assert.That(Reason(Guard(Matching)), Is.EqualTo(
            "Lock sample-stack protects this command, and this session is not a card of this board, so it cannot hold the lock."));
    }

    [Test]
    public void Guard_DeniesWhenTheStateFileIsCorrupt()
    {
        File.WriteAllText(_bed.Paths.StateFile, "{ not json");

        string reason = Reason(Guard(Matching));

        Assert.That(reason, Does.StartWith("Lock sample-stack protects this command, and its state cannot be read (").And.Contain(_bed.Paths.StateFile)
            .And.EndWith("), so the command is refused."));
    }

    [Test]
    public void Guard_DeniesWhenTheStateFileIsMissing()
    {
        File.Delete(_bed.Paths.StateFile);

        Assert.That(Reason(Guard(Matching)), Does.Contain("does not exist").And.Contain("so the command is refused"));
    }

    [Test]
    public void Guard_AllowsAndRecordsWhenTheDefinitionsFileIsMissing()
    {
        File.Delete(_bed.Paths.DefinitionsFile);

        StopHookDelivery delivery = Guard(Matching);
        string log = File.ReadAllText(Path.Combine(_bed.DataDirectory, "logs", "hook-errors.log"));

        Assert.Multiple(() =>
        {
            Assert.That(delivery, Is.EqualTo(StopHookDelivery.Silent));
            Assert.That(log, Does.Contain("guard: The lock guard let a command through unchecked").And.Contain(_bed.Paths.DefinitionsFile));
        });
    }

    [Test]
    public void Guard_AllowsAndRecordsWhenTheDefinitionsFileIsCorrupt()
    {
        File.WriteAllText(_bed.Paths.DefinitionsFile, "[]");

        Assert.Multiple(() =>
        {
            Assert.That(Guard(Matching), Is.EqualTo(StopHookDelivery.Silent));
            Assert.That(File.ReadAllText(Path.Combine(_bed.DataDirectory, "logs", "hook-errors.log")), Does.Contain("guard:"));
        });
    }

    [Test]
    public async Task Guard_NamesEveryLockACommandTouchesThatTheCardDoesNotHold()
    {
        await _bed.Service.ClaimAsync(LockBed.Stack, LockBed.CardB, null, CancellationToken.None);

        string reason = Reason(Guard("sample-stack-reset; print-sample"));

        Assert.That(reason, Is.EqualTo("Lock sample-printer is free; this card has not claimed it."));
    }

    [Test]
    public void Guard_IsSilentForAPayloadWithoutACommand()
    {
        StopHookDelivery delivery = HookProgram.Run([HookProgram.GuardMode],
            () => """{"hook_event_name":"PreToolUse","tool_name":"Read","tool_input":{"file_path":"x"}}""", Variable, Now);

        Assert.That(delivery, Is.EqualTo(StopHookDelivery.Silent));
    }

    [Test]
    public void Decide_LetsACommandThroughWhenAPatternIsNotValidAndSaysWhy()
    {
        LockGuardDecision decision = LockGuard.Decide("anything", "card-a",
            () => [new PackLock("broken", ["("])], () => throw new InvalidOperationException("never read"), Now, TimeZoneInfo.Utc);

        Assert.Multiple(() =>
        {
            Assert.That(decision.Denied, Is.False);
            Assert.That(decision.Error, Does.Contain("not valid"));
        });
    }

    [Test]
    public void DenyJson_IsTheClaudeCodePreToolUseDenyShape()
    {
        JsonObject reply = JsonNode.Parse(LockGuardHook.DenyJson("Lock x is \"free\"."))!.AsObject();
        JsonObject output = reply["hookSpecificOutput"]!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That(reply.Select(property => property.Key), Is.EqualTo(new[] { "hookSpecificOutput" }));
            Assert.That(output.Select(property => (property.Key, (string?)property.Value)), Is.EqualTo(new[]
            {
                ("hookEventName", (string?)"PreToolUse"),
                ("permissionDecision", "deny"),
                ("permissionDecisionReason", "Lock x is \"free\"."),
            }));
        });
    }

    [Test]
    public void When_ShowsAClockTimeTodayAndADateOtherwise()
    {
        DateTimeOffset now = new(2030, 1, 2, 18, 0, 0, TimeSpan.Zero);

        Assert.Multiple(() =>
        {
            Assert.That(LockText.When(new DateTimeOffset(2030, 1, 2, 14, 2, 0, TimeSpan.Zero), now, TimeZoneInfo.Utc), Is.EqualTo("14:02"));
            Assert.That(LockText.When(new DateTimeOffset(2030, 1, 1, 14, 2, 0, TimeSpan.Zero), now, TimeZoneInfo.Utc), Is.EqualTo("2030-01-01 14:02"));
        });
    }

    private StopHookDelivery Guard(string command) =>
        HookProgram.Run([HookProgram.GuardMode], () => new JsonObject
        {
            ["session_id"] = "session-b",
            ["hook_event_name"] = "PreToolUse",
            ["tool_name"] = "Bash",
            ["tool_input"] = new JsonObject { ["command"] = command },
        }.ToJsonString(), Variable, Now);

    private string? Variable(string name) => _variables.TryGetValue(name, out string? value) ? value : null;

    private static string Reason(StopHookDelivery delivery)
    {
        Assert.That(delivery.ExitCode, Is.Zero, "a deny is an answer on stdout with exit 0, not a blocking exit code");

        JsonNode output = JsonNode.Parse(delivery.StandardOutput)!["hookSpecificOutput"]!;

        Assert.That(((string?)output["hookEventName"], (string?)output["permissionDecision"]), Is.EqualTo(("PreToolUse", "deny")));

        return (string)output["permissionDecisionReason"]!;
    }
}
