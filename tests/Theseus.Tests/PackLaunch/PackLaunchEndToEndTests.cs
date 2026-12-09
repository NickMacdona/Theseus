using System.Text.Json.Nodes;
using Theseus.App.Features.Pack;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;
using Theseus.Launcher;
using Theseus.Tests.Features;
using Theseus.Tests.Pack;
using Theseus.Tests.StandIn;
using Theseus.Tests.Views;

namespace Theseus.Tests.PackLaunch;

/// <summary>
/// A loaded pack taking effect on real launches: the contributors the pack module registers, composed
/// by the board's composer, run by the launcher's runner against the stand-in, with the shipped hook.
/// </summary>
[TestFixture]
[NonParallelizable]
public class PackLaunchEndToEndTests
{
    private const string SessionId = "7a7a7a7a-1111-4222-8333-444455556666";
    private const string ForkId = "8b8b8b8b-1111-4222-8333-444455556666";
    private const string WrappedVariable = "THESEUS_TEST_WRAPPED";

    private const string NoTools = """{"steps":[{"type":"turn","tools":[]}]}""";

    private const string HeldTool = """{"steps":[{"type":"turn","tools":[{"name":"Bash","input":{"command":"make"},"holdUntilRelease":true}]}]}""";

    private StandInBoard _board = null!;

    internal StandInSession Session => _board.Session;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");
        _board = new StandInBoard();
    }

    [TearDown]
    public void TearDown() => _board?.Dispose();

    [Test]
    public async Task Launch_GoesThroughThePacksLauncherForAFreshStartAResumeAndAFork()
    {
        ILaunchContributor[] contributors = await ModuleContributorsAsync();
        Session.WriteScenario(NoTools);

        await _board.LaunchAsync(SessionId, "Opening words of the parent.", contributors: contributors);
        await TurnEndedAsync(SessionId);

        StandInLaunch fork = await _board.LaunchAsync(ForkId, "Opening words of the fork.", forkFromSessionId: SessionId, contributors: contributors);
        await TurnEndedAsync(ForkId);
        Session.SendExit(ForkId);
        await fork.ResultAsync();

        Session.SendExit(SessionId);
        await Session.WaitForAsync("the parent to exit", () => Session.ReadRegistry().WithSessionId(SessionId).Any() ? null : "gone");

        StandInLaunch resume = await _board.LaunchAsync(SessionId, "Carry on.", LaunchMode.Resume, contributors: contributors);
        await Session.WaitForAsync("the resumed session's second launch record",
            () => Session.Received(SessionId).Count(line => (string?)line["kind"] == "launch") == 2 ? "resumed" : null);
        await Session.WaitForStatusAsync(SessionId, "idle");

        // Exited here, not killed by the tear-down: a resume killed within seconds is reminted as a fresh session.
        Session.SendExit(SessionId);
        ClaudeRunResult resumed = await resume.ResultAsync();

        Assert.Multiple(() =>
        {
            Assert.That(resumed.ExitCode, Is.Zero);
            Assert.That(resume.Spec.Wrapper, Is.Not.Null);
            Assert.That(Wrapped(SessionId), Is.EqualTo(new[] { "launch-pack", "launch-pack" }), "the fresh start and the resume");
            Assert.That(Wrapped(ForkId), Is.EqualTo(new[] { "launch-pack" }), "the fork");
            Assert.That(resume.Reporter.Reminted, Is.Empty);
        });
    }

    [Test]
    public async Task Launch_WithoutAPackStartsClaudeCodeDirectly()
    {
        Session.WriteScenario(NoTools);

        StandInLaunch launch = await _board.LaunchAsync(SessionId, "Begin the work.", contributors: await ModuleContributorsAsync(PackBinding.None.Instance));
        await TurnEndedAsync(SessionId);

        Assert.Multiple(() =>
        {
            Assert.That(launch.Spec.Wrapper, Is.Null);
            Assert.That(Wrapped(SessionId), Is.Empty);
        });
    }

    [Test]
    public async Task Guard_RefusesTheMarkedToolCallsAndLetsTheOthersRun()
    {
        ILaunchContributor[] contributors = await ModuleContributorsAsync();
        Session.WriteScenario("""
            {"steps":[{"type":"turn","tools":[
              {"name":"Bash","input":{"command":"echo deny-marker"}},
              {"name":"Bash","input":{"command":"echo block-marker"}},
              {"name":"Bash","input":{"command":"make"}},
              {"name":"Glob","input":{"pattern":"**/*.cs"}}]}]}
            """);

        await _board.LaunchAsync(SessionId, "Begin the work.", contributors: contributors);
        await TurnEndedAsync(SessionId, TimeSpan.FromSeconds(90));

        string guardCommand = GuardCommandLine.For(((PackBinding.Loaded)PackLoader.Load(TestPacks.Folder("launch"))).Manifest.Guards.Single());
        List<JsonObject> denied = [.. Session.Received(SessionId).Where(line => (string?)line["kind"] == "tool-denied")];
        List<JsonObject> guardRuns = [.. Session.HookRuns(SessionId).Where(line => (string?)line["command"] == guardCommand)];
        List<string?> ran = [.. Session.HookRuns(SessionId)
            .Where(line => (string?)line["event"] == "PostToolUse" && (string?)line["command"] != guardCommand)
            .Select(line => (string?)line["payload"]!["tool_name"] + " " + (string?)line["payload"]!["tool_input"]!["command"])];

        Assert.Multiple(() =>
        {
            Assert.That(denied.Select(line => ((string?)line["tool"], (string?)line["reason"])), Is.EqualTo(new[]
            {
                ("Bash", "Refused by the launch pack guard."),
                ("Bash", "Blocked by the launch pack guard."),
            }));
            Assert.That(guardRuns.Select(line => (string?)line["payload"]!["tool_input"]!["command"]),
                Is.EqualTo(new[] { "echo deny-marker", "echo block-marker", "make" }), "the guard runs for Bash only");
            Assert.That(guardRuns.Select(line => (int)line["exitCode"]!), Is.EqualTo(new[] { 0, 2, 0 }));
            Assert.That(ran, Is.EqualTo(new[] { "Bash make", "Glob " }), "only the calls the guard let through ran");
            Assert.That(Session.WorkingDirectory, Does.Not.StartWith(TestPacks.Folder("launch")),
                "the guard ran from the session's folder, not the pack's, and still found its own files");
        });
    }

    [Test]
    public async Task StageMove_ReachesAWorkingSessionMidTurn()
    {
        _board.Kinds.Register(StageMoveParticipant.Kind);
        Session.WriteScenario(HeldTool);
        StageMoveParticipant participant = Participant();

        await _board.LaunchAsync(SessionId, "Begin the work.");
        await Session.WaitForHookAsync(SessionId, "the opening prompt's hook", line => (string?)line["event"] == "UserPromptSubmit");
        await Session.WaitForStatusAsync(SessionId, "busy");

        await MoveAsync(participant, "Doing");
        await MoveAsync(participant, "Walk");
        Session.SendRelease(SessionId);

        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the stage fact", line => (string?)line["kind"] == "hook-context");
        SessionMessage told = _board.Mailbox.Delivered(StandInBoard.Card).Single().Message;

        Assert.Multiple(() =>
        {
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.PostToolUse));
            Assert.That((string?)context["text"], Is.EqualTo($"[board:{told.Id}] {Stages().StageFor("Walk")!.Line}"));
            Assert.That((string?)context["text"], Does.Contain(Path.Combine(TestPacks.Folder("launch"), "stages", "walk.md")));
        });
    }

    [Test]
    public async Task StageMove_ReachesAnIdleSessionWithItsNextPrompt()
    {
        _board.Kinds.Register(StageMoveParticipant.Kind);
        Session.WriteScenario(NoTools);
        StageMoveParticipant participant = Participant();

        await _board.LaunchAsync(SessionId, "Begin the work.");
        await TurnEndedAsync(SessionId);

        await MoveAsync(participant, "Doing");
        await MoveAsync(participant, "Walk");
        Session.SendPrompt(SessionId, "Carry on.");

        JsonObject context = await Session.WaitForReceivedAsync(SessionId, "the stage fact", line => (string?)line["kind"] == "hook-context");

        Assert.Multiple(() =>
        {
            Assert.That((string?)context["event"], Is.EqualTo(HookEvents.UserPromptSubmit));
            Assert.That((string?)context["text"], Does.EndWith(Stages().StageFor("Walk")!.Line));
        });
    }

    private static PackStages Stages() => new(PackLoader.Load(TestPacks.Folder("launch")));

    private StageMoveParticipant Participant() =>
        new(Stages(), new CardDataStore(_board.Paths.CardsRoot), _board.Mailbox, _board.Kinds, () => ["Doing", "Walk", "Done"]);

    private async Task MoveAsync(StageMoveParticipant participant, string lane)
    {
        Workstream card = new(StandInBoard.Card, "Sample card", "#208DD7", false, Session.WorkingDirectory, [], "Carry on.", 0, lane,
            false, false, false, SessionId, [], null, DateTimeOffset.UtcNow);
        LiveSession live = Session.ReadRegistry().WithSessionId(SessionId).Single();

        await participant.GatherAsync(new BoardSnapshot([card], [live], DateTimeOffset.UtcNow), CancellationToken.None);
    }

    /// <summary>The launch contributors the pack module registers, read from a shell composed as the application composes it.</summary>
    private static async Task<ILaunchContributor[]> ModuleContributorsAsync(PackBinding? pack = null)
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture(pack ?? PackLoader.Load(TestPacks.Folder("launch"))));

        return WpfHost.Run(() =>
        {
            fixture.Run(new PackModule());

            return fixture.Registry.Contributions<ILaunchContributor>().ToArray();
        });
    }

    private IReadOnlyList<string?> Wrapped(string sessionId) =>
        [.. Session.Received(sessionId)
            .Where(line => (string?)line["kind"] == "environment" && (string?)line["name"] == WrappedVariable)
            .Select(line => (string?)line["value"])];

    private async Task TurnEndedAsync(string sessionId, TimeSpan? timeout = null)
    {
        await Session.WaitForHookAsync(sessionId, "the end of the opening turn", line => (string?)line["event"] == "Stop", timeout);
        await Session.WaitForStatusAsync(sessionId, "idle");
    }
}
