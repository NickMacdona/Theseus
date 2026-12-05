using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Model.Primitives;

namespace Theseus.Tests.Primitives;

[TestFixture]
public class ClaudeJsonFileTests
{
    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true };

    private string _directory = string.Empty;
    private string _path = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-claude-file-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "settings.json");
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void APatch_SetsOnlyItsKey_AndKeepsTheOldFileAsPrevious()
    {
        File.WriteAllText(_path, """{ "model": "opus", "theirs": [1, 2] }""");
        ClaudeJsonFile file = new(_path, "the settings");

        ClaudePatchOutcome outcome = file.Patch(Editable, settings => settings["mine"] = true, Written);

        JsonObject written = (JsonObject)JsonNode.Parse(File.ReadAllText(_path))!;
        Assert.That(outcome, Is.EqualTo(ClaudePatchOutcome.Written));
        Assert.That((written["model"]!.GetValue<string>(), written["mine"]!.GetValue<bool>(), written["theirs"]!.AsArray().Count),
            Is.EqualTo(("opus", true, 2)));
        Assert.That(File.ReadAllText(file.PreviousPath), Does.Contain("opus").And.Not.Contain("mine"));
    }

    [Test]
    public void APatchThatChangesNothing_DoesNotWrite()
    {
        File.WriteAllText(_path, """{ "mine": true }""");
        ClaudeJsonFile file = new(_path, "the settings");

        Assert.That(file.Patch(Editable, settings => settings["mine"] = true, Written), Is.EqualTo(ClaudePatchOutcome.Unchanged));
        Assert.That(File.Exists(file.PreviousPath), Is.False);
    }

    [Test]
    public void AFileThatIsNotEditable_IsLeftAsItIs()
    {
        File.WriteAllText(_path, "[ 1, 2 ]");
        ClaudeJsonFile file = new(_path, "the settings");

        Assert.That(file.Patch(Editable, settings => settings["mine"] = true, Written), Is.EqualTo(ClaudePatchOutcome.NotEditable));
        Assert.That(File.ReadAllText(_path), Is.EqualTo("[ 1, 2 ]"));
    }

    [Test]
    public void AChangeClaudeCodeMakes_WhileThePatchIsWorkedOut_IsKept()
    {
        File.WriteAllText(_path, """{ "model": "opus" }""");
        ClaudeJsonFile file = new(_path, "the settings");
        bool changedUnderneath = false;

        file.Patch(text =>
        {
            if (!changedUnderneath)
            {
                changedUnderneath = true;
                File.WriteAllText(_path, """{ "model": "sonnet" }""");
            }

            return Editable(text);
        }, settings => settings["mine"] = true, Written);

        JsonObject written = (JsonObject)JsonNode.Parse(File.ReadAllText(_path))!;
        Assert.That((written["model"]!.GetValue<string>(), written["mine"]!.GetValue<bool>()), Is.EqualTo(("sonnet", true)));
    }

    [Test]
    public void NoFile_IsCreated_WithThePatch()
    {
        ClaudeJsonFile file = new(_path, "the settings");

        Assert.That(file.Patch(Editable, settings => settings["mine"] = true, Written), Is.EqualTo(ClaudePatchOutcome.Written));
        Assert.That(File.ReadAllText(_path), Does.Contain("mine"));
    }

    [Test]
    public void NoFolder_IsCreated_WithTheFile()
    {
        ClaudeJsonFile file = new(Path.Combine(_directory, ".claude", "settings.json"), "the settings");

        Assert.That(file.Patch(Editable, settings => settings["mine"] = true, Written), Is.EqualTo(ClaudePatchOutcome.Written));
    }

    [Test]
    public void AFileThatKeepsNoPrevious_LeavesNoCopyBesideIt()
    {
        File.WriteAllText(_path, """{ "account": "someone" }""");
        ClaudeJsonFile file = new(_path, "the configuration", keepsPrevious: false);

        file.Patch(Editable, settings => settings["mine"] = true, Written);

        Assert.That(File.Exists(file.PreviousPath), Is.False);
    }

    private static JsonObject? Editable(string? text) => text is null ? [] : JsonNode.Parse(text) as JsonObject;
}
