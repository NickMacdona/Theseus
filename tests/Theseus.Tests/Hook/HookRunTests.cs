using System.Text;
using Theseus.Core.Stopping;
using Theseus.Hook;

namespace Theseus.Tests.Hook;

/// <summary>
/// The hook's entry point, driven as Claude Code drives it: an event on standard input, an exit code and two streams out.
/// It must stay silent when it fails, so these also prove a failure leaves one line in its failure log instead.
/// </summary>
public sealed class HookRunTests
{
    private const string Session = "6f1c2a3b-4d5e-4f60-8a7b-9c0d1e2f3a4b";

    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private string _folder = string.Empty;

    [SetUp]
    public void Create() => _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "theseus-hook-" + Guid.NewGuid().ToString("N"))).FullName;

    [TearDown]
    public void Remove() => Directory.Delete(_folder, recursive: true);

    [Test]
    public void NoInput_SaysNothing_AndExitsZero()
    {
        (int exit, string output, string error) = Run(Folders(), string.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(exit, Is.Zero);
            Assert.That(output + error, Is.Empty);
            Assert.That(File.Exists(Folders().FailureLog), Is.False, "nothing failed");
        });
    }

    [Test]
    public void AStopRequestWaiting_IsDeliveredOnStop_ByExitingTwo()
    {
        HookFolders folders = Folders();

        Request(folders);

        (int exit, string output, string error) = Run(folders, Event("Stop"));

        Assert.Multiple(() =>
        {
            Assert.That(exit, Is.EqualTo(2));
            Assert.That(error, Is.EqualTo("Write your handover."));
            Assert.That(output, Is.Empty);
        });
    }

    [Test]
    public void AThrownStoreError_WritesOneLogLine_AndTheHookStillAnswers()
    {
        HookFolders folders = Folders() with { PermissionPrompts = Broken() };

        Request(folders);

        (int exit, _, string error) = Run(folders, Event("Stop"));

        Assert.Multiple(() =>
        {
            Assert.That(exit, Is.EqualTo(2), "the stop request is still delivered");
            Assert.That(error, Is.EqualTo("Write your handover."));
            Assert.That(File.ReadAllLines(folders.FailureLog), Has.Length.EqualTo(1));
            Assert.That(File.ReadAllText(folders.FailureLog),
                Does.Match(@"^\[\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3}\] \[Warning\] <Theseus\.Hook> Recording the session's prompt failed: "));
        });
    }

    [Test]
    public void AFailureOfTheWholeHook_IsLogged_AndAnsweredWithNothing()
    {
        HookFolders folders = Folders() with { StopRequests = string.Empty };

        (int exit, string output, string error) = Run(folders, Event("Stop"));

        Assert.Multiple(() =>
        {
            Assert.That(exit, Is.Zero);
            Assert.That(output + error, Is.Empty, "the session learns nothing of the failure");
            Assert.That(File.ReadAllText(folders.FailureLog), Does.Contain("<Theseus.Hook> The hook failed: "));
        });
    }

    [Test]
    public void FailuresInQuickSuccession_WriteOneLine_UntilTheQuietPeriodHasPassed()
    {
        HookFolders folders = Folders() with { StopRequests = string.Empty };

        Run(folders, Event("Stop"), Now);
        Run(folders, Event("Stop"), Now.AddMinutes(5));
        int soon = File.ReadAllLines(folders.FailureLog).Length;

        Run(folders, Event("Stop"), Now.AddMinutes(11));

        Assert.Multiple(() =>
        {
            Assert.That(soon, Is.EqualTo(1));
            Assert.That(File.ReadAllLines(folders.FailureLog), Has.Length.EqualTo(2));
        });
    }

    [Test]
    public void AFailureLogThatCannotBeWritten_StillLeavesTheSessionUntold()
    {
        HookFolders folders = Folders() with { StopRequests = string.Empty, FailureLog = Broken() };

        (int exit, string output, string error) = Run(folders, Event("Stop"));

        Assert.Multiple(() =>
        {
            Assert.That(exit, Is.Zero);
            Assert.That(output + error, Is.Empty);
        });
    }

    private HookFolders Folders() =>
        new(Path.Combine(_folder, "stop-requests"), Path.Combine(_folder, "tell-requests"), Path.Combine(_folder, "prompts"),
            Path.Combine(_folder, "questions"), Path.Combine(_folder, "status-seen"), Path.Combine(_folder, "status.json"),
            Path.Combine(_folder, "logs", "hook-failures.log"));

    /// <summary>A path the file APIs refuse with an argument error, which the stores do not catch.</summary>
    private string Broken() => Path.Combine(_folder, "bro\0ken");

    private static void Request(HookFolders folders) =>
        new StopRequestStore(folders.StopRequests).Write(
            new PendingStopRequest(Session, "card", "Card", "Write your handover.", Now.AddMinutes(-1), Now.AddHours(1)));

    private static string Event(string name) => $$"""{"session_id":"{{Session}}","hook_event_name":"{{name}}"}""";

    private static (int Exit, string Output, string Error) Run(HookFolders folders, string input, DateTimeOffset? at = null)
    {
        DateTimeOffset now = at ?? Now;
        using MemoryStream standardInput = new(Encoding.UTF8.GetBytes(input));
        using StringWriter output = new();
        using StringWriter error = new();
        int exit = new HookRun(folders, new HookFailureLog(folders.FailureLog, TimeSpan.FromMinutes(10)), () => now)
            .Run([], standardInput, output, error);

        return (exit, output.ToString(), error.ToString());
    }
}
