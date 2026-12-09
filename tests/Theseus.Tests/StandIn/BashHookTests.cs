using System.Text.Json.Nodes;
using Theseus.Tests.Locks;
using Theseus.Tests.PackLaunch;

namespace Theseus.Tests.StandIn;

/// <summary>
/// The real Claude Code runs hook commands through bash on Windows when it finds one; the stand-in
/// runs them through <c>cmd</c> unless told otherwise. This runs the delivery, lock guard and pack
/// guard scenarios again with every hook handed to bash, and with the shipped hook in a folder whose
/// name has a space, so the command lines the board writes are proved in the shell that reads
/// backslashes and quotes differently. Skipped where no bash is on PATH.
/// </summary>
[TestFixture]
[NonParallelizable]
[Category("Bash")]
public class BashHookTests
{
    private const string ShellVariable = "THESEUS_STANDIN_HOOK_SHELL";

    private string? _hookFolder;

    [TearDown]
    public void TearDown()
    {
        Environment.SetEnvironmentVariable(ShellVariable, null);
        StandInSession.HookExecutableOverride = null;

        if (_hookFolder is not null && Directory.Exists(_hookFolder))
        {
            Directory.Delete(_hookFolder, recursive: true);
        }
    }

    [Test]
    [CancelAfter(300_000)]
    public async Task HookCommandLinesTheBoardWrites_DeliverAndGuardWhenRunThroughBash()
    {
        if (FindBash() is not { } bash)
        {
            Assert.Ignore("No bash was found on PATH, so hooks cannot be run through it here.");

            return;
        }

        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");

        _hookFolder = Path.Combine(Path.GetTempPath(), $"theseus hook in bash {Guid.NewGuid():N}");
        CopyFolder(Path.GetDirectoryName(StandInSession.HookExecutable)!, _hookFolder);
        StandInSession.HookExecutableOverride = Path.Combine(_hookFolder, Path.GetFileName(StandInSession.HookExecutable));
        Environment.SetEnvironmentVariable(ShellVariable, bash);

        StandInEngineTests delivery = new();
        delivery.SetUp();

        try
        {
            await delivery.Message_ReachesAWorkingSessionMidTurnAndIsConfirmedFromItsTranscript();
            RanThroughBash(delivery.Session, "deliver");
        }
        finally
        {
            delivery.TearDown();
        }

        LocksStandInTests lockGuard = new();
        lockGuard.SetUp();

        try
        {
            await lockGuard.Guard_LetsOnlyTheHoldingCardRunAMatchingCommandAndTheLockPassesToTheWaitingCard();
            RanThroughBash(lockGuard.Session, "guard");
        }
        finally
        {
            await lockGuard.TearDown();
        }

        PackLaunchEndToEndTests packGuard = new();
        packGuard.SetUp();

        try
        {
            await packGuard.Guard_RefusesTheMarkedToolCallsAndLetsTheOthersRun();
            RanThroughBash(packGuard.Session, null);
        }
        finally
        {
            packGuard.TearDown();
        }
    }

    /// <summary>Every hook of the scenario ran in bash and none failed to start, and the board's own command was among them.</summary>
    private static void RanThroughBash(StandInSession session, string? boardMode)
    {
        IReadOnlyList<JsonObject> runs = session.AllHookRuns();

        Assert.Multiple(() =>
        {
            Assert.That(runs, Is.Not.Empty);
            Assert.That(runs.Select(run => (string?)run["shell"]).Distinct(), Is.EqualTo(new[] { "bash" }));
            Assert.That(runs.Where(run => (int?)run["exitCode"] is 126 or 127 or -1)
                    .Select(run => $"{(string?)run["command"]} -> {(int?)run["exitCode"]}: {(string?)run["stderr"]}"),
                Is.Empty, "bash could not find or start a hook command");

            if (boardMode is not null)
            {
                Assert.That(runs.Select(run => (string?)run["command"]),
                    Has.Some.EqualTo($"\"{StandInSession.HookExecutable}\" {boardMode}"), "the command line the board wrote, as written");
            }
        });
    }

    /// <summary>The first bash on PATH that is not the Windows launcher for a Linux subsystem, which cannot run a Windows executable by its path.</summary>
    private static string? FindBash()
    {
        string system = Environment.GetFolderPath(Environment.SpecialFolder.System);

        return (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(Path.IsPathFullyQualified)
            .Where(directory => !string.Equals(Path.TrimEndingDirectorySeparator(directory), system, StringComparison.OrdinalIgnoreCase))
            .Select(directory => Path.Combine(directory, OperatingSystem.IsWindows() ? "bash.exe" : "bash"))
            .FirstOrDefault(File.Exists);
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);

        foreach (string file in Directory.GetFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }

        foreach (string folder in Directory.GetDirectories(from))
        {
            CopyFolder(folder, Path.Combine(to, Path.GetFileName(folder)));
        }
    }
}
