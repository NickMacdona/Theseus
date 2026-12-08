using Theseus.Core.Launching;
using Theseus.Core.Terminal;

namespace Theseus.Tests.Terminal;

[TestFixture]
public class ClaudeArgumentBuilderTests
{
    private const string SessionId = "3f2b1c40-9d5e-4a10-8b77-2c9e1d4a55aa";
    private const string ParentSessionId = "99999999-2222-3333-4444-555555555555";

    private static LaunchSpec Spec(
        LaunchMode mode = LaunchMode.FirstRun,
        string name = "Contact form validation",
        string prompt = "Pick up where we left off.",
        IReadOnlyList<string>? addDirectories = null) =>
        new(SessionId, mode, @"C:\Users\dev\AppData\Roaming\npm\claude.cmd", @"C:\work\repo",
            name, prompt, addDirectories ?? []);

    [Test]
    public void Build_MintsTheIdentityOnAFirstRun()
    {
        var argv = ClaudeArgumentBuilder.Build(Spec()).ToList();

        Assert.That(argv[0], Is.EqualTo("--session-id"));
        Assert.That(argv[1], Is.EqualTo(SessionId));
    }

    [Test]
    public void Build_ContinuesTheSameIdentityOnAResume()
    {
        var argv = ClaudeArgumentBuilder.Build(Spec(LaunchMode.Resume)).ToList();

        Assert.That(argv[0], Is.EqualTo("--resume"));
        Assert.That(argv[1], Is.EqualTo(SessionId));
    }

    [Test]
    public void Build_NamesTheSession()
    {
        var argv = ClaudeArgumentBuilder.Build(Spec()).ToList();

        Assert.That(argv[argv.IndexOf("-n") + 1], Is.EqualTo("Contact form validation"));
    }

    [Test]
    public void Build_PutsThePromptBeforeAddDirBecauseAddDirIsVariadic()
    {
        var argv = ClaudeArgumentBuilder.Build(
            Spec(addDirectories: [@"C:\work\repo\Core", @"C:\work\repo\Nexus"])).ToList();

        Assert.That(argv.IndexOf("Pick up where we left off."),
            Is.LessThan(argv.IndexOf("--add-dir")));
    }

    [Test]
    public void Build_PlacesEveryExtraDirectoryAfterASingleAddDirFlag()
    {
        var argv = ClaudeArgumentBuilder.Build(
            Spec(addDirectories: [@"C:\work\repo\Core", @"C:\work\repo\Nexus"])).ToList();

        Assert.That(argv.Count(a => a == "--add-dir"), Is.EqualTo(1));
        Assert.That(argv[^2], Is.EqualTo(@"C:\work\repo\Core"));
        Assert.That(argv[^1], Is.EqualTo(@"C:\work\repo\Nexus"));
    }

    [Test]
    public void Build_OmitsAddDirEntirelyWhenThereAreNoExtraDirectories()
    {
        var argv = ClaudeArgumentBuilder.Build(Spec()).ToList();

        Assert.That(argv, Does.Not.Contain("--add-dir"));
    }

    [Test]
    public void Build_OmitsThePromptWhenThereIsNoneRatherThanPassingAnEmptyArgument()
    {
        var argv = ClaudeArgumentBuilder.Build(Spec(prompt: "   ")).ToList();

        Assert.That(argv, Has.No.Member(string.Empty));
        Assert.That(argv, Has.Count.EqualTo(4));
    }

    [Test]
    public void Build_OmitsTheNameWhenThereIsNone()
    {
        var argv = ClaudeArgumentBuilder.Build(Spec(name: "")).ToList();

        Assert.That(argv, Does.Not.Contain("-n"));
    }

    [Test]
    public void Build_LeavesValuesUnescapedBecauseNoneOfThemReachTheTerminalCommandLine()
    {
        var argv = ClaudeArgumentBuilder.Build(Spec(name: "A;B", prompt: "run x; then y")).ToList();

        Assert.That(argv, Does.Contain("A;B"));
        Assert.That(argv, Does.Contain("run x; then y"));
    }

    [Test]
    public void Build_PassesTheSettingsFileStraightAfterTheIdentity()
    {
        IReadOnlyList<string> argv = ClaudeArgumentBuilder.Build(Spec() with { SettingsPath = @"C:\data\launch-settings\l-1.json" });

        Assert.That(argv, Is.EqualTo(new[]
        {
            "--session-id", SessionId, "--settings", @"C:\data\launch-settings\l-1.json",
            "-n", "Contact form validation", "Pick up where we left off.",
        }));
    }

    [Test]
    public void Build_PassesTheSettingsFileOnAResumeToo()
    {
        IReadOnlyList<string> argv = ClaudeArgumentBuilder.Build(
            Spec(LaunchMode.Resume) with { SettingsPath = @"C:\data\launch-settings\l-1.json" });

        Assert.That(argv.Take(4), Is.EqualTo(new[] { "--resume", SessionId, "--settings", @"C:\data\launch-settings\l-1.json" }));
    }

    [TestCase(null)]
    [TestCase("  ")]
    public void Build_OmitsSettingsWhenThereIsNoFile(string? settingsPath)
    {
        Assert.That(ClaudeArgumentBuilder.Build(Spec() with { SettingsPath = settingsPath }), Does.Not.Contain("--settings"));
    }

    [Test]
    public void Build_ForksTheParentUnderTheMintedIdentity()
    {
        IReadOnlyList<string> argv = ClaudeArgumentBuilder.Build(Spec() with { ForkFromSessionId = ParentSessionId });

        Assert.That(argv, Is.EqualTo(new[]
        {
            "--resume", ParentSessionId, "--fork-session", "--session-id", SessionId,
            "-n", "Contact form validation", "Pick up where we left off.",
        }));
    }

    [Test]
    public void Build_OnAForkWithEverything_KeepsThePromptAheadOfTheVariadicFlags()
    {
        LaunchSpec spec = Spec(addDirectories: [@"C:\work\repo\Core"]) with
        {
            ForkFromSessionId = ParentSessionId,
            SettingsPath = @"C:\data\launch-settings\l-1.json",
            McpConfig = "{}",
            AllowedTools = "mcp__theseus__whoami",
        };

        IReadOnlyList<string> argv = ClaudeArgumentBuilder.Build(spec);

        Assert.That(argv, Is.EqualTo(new[]
        {
            "--resume", ParentSessionId, "--fork-session", "--session-id", SessionId,
            "--settings", @"C:\data\launch-settings\l-1.json",
            "-n", "Contact form validation", "Pick up where we left off.",
            "--add-dir", @"C:\work\repo\Core",
            "--allowedTools", "mcp__theseus__whoami", "--mcp-config", "{}",
        }));
    }

    [Test]
    public void Build_RefusesALaunchThatIsBothAResumeAndAFork()
    {
        Assert.That(() => ClaudeArgumentBuilder.Build(Spec(LaunchMode.Resume) with { ForkFromSessionId = ParentSessionId }),
            Throws.ArgumentException.With.Message.Contains(ParentSessionId));
    }

    [Test]
    public void Build_TreatsABlankForkAsNoFork()
    {
        Assert.That(ClaudeArgumentBuilder.Build(Spec() with { ForkFromSessionId = " " }).Take(2),
            Is.EqualTo(new[] { "--session-id", SessionId }));
    }
}
