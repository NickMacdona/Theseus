using System.Diagnostics;
using System.Text.Json;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Holdout;

/// <summary>
/// A checking session's scratch worktree: a verifier may write in the one its environment names, inside Theseus's own
/// scratch folder, and nowhere else new. The branch under test, the holdout and Theseus's own files stay closed.
/// </summary>
[TestFixture]
public class HoldoutGuardScratchTests
{
    private const string Holdout = @"C:\holdout";

    private string _local = string.Empty;
    private string _settings = string.Empty;
    private string _scratch = string.Empty;

    [OneTimeSetUp]
    public void WriteSettings()
    {
        _local = Path.Combine(Path.GetTempPath(), "theseus-scratch-guard-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_local);
        _settings = Path.Combine(_local, "settings.json");
        File.WriteAllText(_settings, JsonSerializer.Serialize(new { holdoutFolder = Holdout }));
        _scratch = Path.Combine(_local, "Theseus-scratch", "builder");
    }

    [OneTimeTearDown]
    public void RemoveSettings() => Directory.Delete(_local, recursive: true);

    [TestCase("Write")]
    [TestCase("Edit")]
    public void AVerifier_MayWriteInItsScratchWorktree(string tool)
    {
        Assert.That(Guard(tool, Path.Combine(_scratch, "src", "Login.cs"), _scratch), Is.False);
    }

    [Test]
    public void AVerifier_StillMayNotWriteTheBranchUnderTest()
    {
        Assert.That(Guard("Write", @"C:\work\repo\src\Login.cs", _scratch), Is.True);
    }

    [Test]
    public void AVerifier_StillMayNotWriteTheScenarios()
    {
        Assert.That(Guard("Write", @"C:\holdout\scenarios\login.md", _scratch), Is.True);
    }

    [Test]
    public void AScratchVariableOutsideTheseussScratchFolder_OpensNothing()
    {
        Assert.That(Guard("Write", @"C:\work\repo\src\Login.cs", @"C:\work\repo"), Is.True);
    }

    [Test]
    public void AScratchVariableNamingTheScratchFolderItself_OpensNothing()
    {
        string root = Path.Combine(_local, "Theseus-scratch");

        Assert.That(Guard("Write", Path.Combine(root, "other", "x.cs"), root), Is.True);
    }

    [Test]
    public void AScratchWorktreeInsideTheDataFolder_OpensNothing()
    {
        string inData = Path.Combine(_local, "Theseus", "scratch", "builder");

        Assert.That(Guard("Write", Path.Combine(inData, "src", "Login.cs"), inData), Is.True);
    }

    [Test]
    public void TheseussOwnFiles_StayClosed_EvenWithAScratchWorktree()
    {
        Assert.That(Guard("Write", Path.Combine(_local, "Theseus", "settings.json"), _scratch), Is.True);
    }

    [Test]
    public void ASessionWithNoRole_GainsNothingFromAScratchVariable()
    {
        Assert.That(Guard("Write", Path.Combine(_scratch, "x.cs"), _scratch, role: null), Is.False, "no role was never stopped writing code");
        Assert.That(Guard("Write", @"C:\holdout\scenarios\login.md", _scratch, role: null), Is.True);
    }

    private bool Guard(string tool, string target, string scratch, string? role = "verifier")
    {
        string? node = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator)
            .Select(directory => Path.Combine(directory, "node.exe")).FirstOrDefault(File.Exists);
        if (node is null)
        {
            Assert.Ignore("Node is not installed here.");
        }

        string script = Path.Combine(new SourceTree().Root, "tools", "holdout", "holdout-guard.js");
        ProcessStartInfo start = new ProcessStartInfo(node!, $"\"{script}\"")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        start.Environment["THESEUS_SETTINGS"] = _settings;
        start.Environment["LOCALAPPDATA"] = _local;
        start.Environment["THESEUS_SCRATCH"] = scratch;
        start.Environment.Remove("THESEUS_ROLE");
        start.Environment.Remove("THESEUS_HOLDOUT_AUTHOR");

        if (role is not null)
        {
            start.Environment["THESEUS_ROLE"] = role;
        }

        using Process process = Process.Start(start)!;
        process.StandardInput.Write(JsonSerializer.Serialize(new
        {
            tool_name = tool,
            tool_input = new Dictionary<string, string> { ["file_path"] = target },
        }));
        process.StandardInput.Close();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit(30_000);

        return output.Contains("\"deny\"", StringComparison.Ordinal);
    }
}
