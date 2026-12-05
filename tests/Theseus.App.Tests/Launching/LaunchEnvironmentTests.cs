using Theseus.Model.Abstractions;
using Theseus.Model.Domain;
using Theseus.Model.Launching;
using Theseus.Launcher;

namespace Theseus.Tests.Launching;

/// <summary>
/// A card's role reaches its session's hooks as an environment variable set on the claude process, which the session's
/// own commands cannot change.
/// </summary>
[TestFixture]
public class LaunchEnvironmentTests
{
    private static readonly DateTimeOffset Expiry = new(2026, 11, 19, 18, 0, 0, TimeSpan.Zero);

    [Test]
    public void AVerifiersLaunch_SetsTheRoleVariable()
    {
        Assert.That(Plan(WorkstreamRole.Verifier).Ticket.Spec.Environment,
            Is.EqualTo(new Dictionary<string, string> { ["THESEUS_ROLE"] = "verifier", ["THESEUS_CARD"] = "checking" }));
    }

    [Test]
    public void ALaunchWithNoRole_SetsNoRoleVariable_OnlyTheCard()
    {
        Assert.That(Plan(WorkstreamRole.None).Ticket.Spec.Environment,
            Is.EqualTo(new Dictionary<string, string> { ["THESEUS_CARD"] = "checking" }),
            "a card with no role carries no role; the card is for the lock script");
    }

    [Test]
    public void ATestsCardsLaunch_IsAVerifier_WithItsStepsScratchWorktree()
    {
        Assert.That(Plan(WorkstreamRole.Tester, "builder", @"C:\scratch").Ticket.Spec.Environment, Is.EqualTo(new Dictionary<string, string>
        {
            ["THESEUS_ROLE"] = "verifier", ["THESEUS_CARD"] = "checking", ["THESEUS_SCRATCH"] = @"C:\scratch\builder",
        }));
    }

    [Test]
    public void AReviewCardsLaunch_GetsNoScratchWorktree()
    {
        Assert.That(Plan(WorkstreamRole.Reviewer, "builder", @"C:\scratch").Ticket.Spec.Environment.Keys, Has.None.EqualTo("THESEUS_SCRATCH"));
    }

    [Test]
    public void TheLauncher_StartsClaudeWithTheSpecsVariables()
    {
        RecordingLauncher launcher = new RecordingLauncher();
        LaunchSpec spec = new LaunchSpec("session-1", LaunchMode.FirstRun, @"C:\claude.cmd", @"C:\work\repo", "Verify",
            "Carry on.", [])
        {
            Environment = new Dictionary<string, string> { ["THESEUS_ROLE"] = "verifier" },
        };

        new ClaudeProcessRunner(launcher, new FixedIds(), new FixedClock()).Run(spec, new SilentReporter());

        Assert.That(launcher.Requests.Single().Environment,
            Is.EqualTo(new Dictionary<string, string> { ["THESEUS_ROLE"] = "verifier", ["THESEUS_SESSION_ID"] = "session-1" }));
    }

    private static WorkstreamLaunchPlan Plan(WorkstreamRole role, string? checksFor = null, string? scratchFolder = null)
    {
        Workstream workstream = new Workstream("checking", "Verify: something", "#C0392B", ColorIsManual: true,
            @"C:\holdout", [@"C:\work\repo"], "Carry on.", 1, "Today",
            IsBlocked: false, ReopenTomorrow: true, IsArchived: false, LastSessionId: null,
            [], null, DateTimeOffset.UtcNow)
        {
            Role = role,
            ChecksFor = checksFor,
        };

        WorkstreamLaunchRequest request = new WorkstreamLaunchRequest(workstream, "abc123", "session-1", LaunchMode.FirstRun,
            @"C:\claude.exe", @"C:\WindowsTerminal.exe", @"C:\Theseus.Launcher.exe", "Theseus.Launch", "theseus",
            "Carry on.")
        {
            ScratchFolder = scratchFolder,
        };

        return WorkstreamLaunchPlanner.Plan(request, Expiry);
    }

    private sealed class RecordingLauncher : IProcessRunner
    {
        public List<ProcessStartRequest> Requests { get; } = [];

        public IProcessHandle Start(ProcessStartRequest request)
        {
            Requests.Add(request);

            return new ExitedHandle();
        }
    }

    private sealed class ExitedHandle : IProcessHandle
    {
        public int ProcessId => 1000;

        public int WaitForExit() => 0;

        public void Dispose()
        {
        }
    }

    private sealed class FixedIds : ISessionIdFactory
    {
        public string Create() => "minted";
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Expiry;
    }

    private sealed class SilentReporter : ILaunchReporter
    {
        public void Started(string sessionId, int claudeProcessId)
        {
        }

        public void Reminted(string previousSessionId, string newSessionId, string reason)
        {
        }

        public void Exited(string sessionId, int exitCode, long durationMs)
        {
        }
    }
}
