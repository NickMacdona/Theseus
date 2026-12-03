using System.Text.Json.Nodes;
using Theseus.Model.Trust;

namespace Theseus.Tests.Trust;

/// <summary>
/// Pre-trusting the folders Theseus starts sessions in: Claude Code
/// asked to trust every added folder on every start, because its answer to an added folder lasts one session.
/// </summary>
[TestFixture]
public class ClaudeFolderTrustTests
{
    private string _root = null!;
    private string _config = null!;
    private string _undo = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "theseus-trust-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _config = Path.Combine(_root, "config.json");
        _undo = Path.Combine(_root, "undo.json");
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    [Test]
    public void Needs_KeysAWorktreeByItsMainRepository()
    {
        string main = Repository("src", "repo");
        string worktree = Worktree(main, "work", "feature", "repo");
        Config(new JsonObject());

        IReadOnlyList<FolderTrustNeed> needs = Trust().Needs([worktree]);

        Assert.That(needs.Select(need => need.Key), Is.EqualTo(new[] { Spelled(main) }),
            "Claude Code records a worktree's trust against the repository it belongs to");
    }

    [Test]
    public void Needs_GivesOneNeedForTwoWorktreesOfOneRepository()
    {
        string main = Repository("src", "repo");
        Config(new JsonObject());

        IReadOnlyList<FolderTrustNeed> needs = Trust().Needs([Worktree(main, "work", "one", "repo"), Worktree(main, "work", "two", "repo")]);

        Assert.That(needs, Has.Count.EqualTo(1));
    }

    [Test]
    public void Needs_LeavesOutAFolderTrustedThroughAParentOutsideAnyRepository()
    {
        string notes = Directory.CreateDirectory(Path.Combine(_root, "hq", "notes")).FullName;
        Config(Projects((Spelled(Path.Combine(_root, "hq")), true)));

        Assert.That(Trust().Needs([notes]), Is.Empty);
    }

    [Test]
    public void Needs_DoesNotInheritAParentsTrustAcrossARepositorysRoot()
    {
        string main = Repository("trusted", "repo");
        Config(Projects((Spelled(Path.Combine(_root, "trusted")), true)));

        Assert.That(Trust().Needs([main]).Select(need => need.Key), Is.EqualTo(new[] { Spelled(main) }),
            "Claude Code's lookup stops at the repository's root, so a trusted parent does not cover it");
    }

    [Test]
    public void Needs_LeavesOutAMissingFolder()
    {
        Config(new JsonObject());

        Assert.That(Trust().Needs([Path.Combine(_root, "gone")]), Is.Empty);
    }

    [Test]
    public void Trust_SetsTheFlagAndKeepsEverythingElseInTheFile()
    {
        string main = Repository("src", "repo");
        JsonObject other = Projects((Spelled(main), false));
        other["numStartups"] = 42;
        ((JsonObject)other["projects"]![Spelled(main)]!)["lastCost"] = 1.5;
        Config(other);
        ClaudeFolderTrust trust = Trust();

        FolderTrustOutcome outcome = trust.Trust(trust.Needs([main]));
        JsonObject written = Read();

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Succeeded, Is.True, outcome.Message);
            Assert.That(written["numStartups"]!.GetValue<int>(), Is.EqualTo(42));
            Assert.That(written["projects"]![Spelled(main)]!["hasTrustDialogAccepted"]!.GetValue<bool>(), Is.True);
            Assert.That(written["projects"]![Spelled(main)]!["lastCost"]!.GetValue<double>(), Is.EqualTo(1.5));
            Assert.That(trust.Needs([main]), Is.Empty);
        });
    }

    [Test]
    public void Change_NamesTheFileAndEveryRecordBeforeAnythingIsWritten()
    {
        string main = Repository("src", "repo");
        string worktree = Worktree(main, "work", "feature", "repo");
        Config(new JsonObject());
        string before = File.ReadAllText(_config);
        ClaudeFolderTrust trust = Trust();

        string change = trust.Change(trust.Needs([worktree]));

        Assert.Multiple(() =>
        {
            Assert.That(change, Does.Contain(_config));
            Assert.That(change, Does.Contain($"projects[\"{Spelled(main)}\"].hasTrustDialogAccepted = true"));
            Assert.That(change, Does.Contain(worktree));
            Assert.That(File.ReadAllText(_config), Is.EqualTo(before));
        });
    }

    [Test]
    public void Undo_RemovesARecordItCreatedAndClearsTheFlagItSetOnAnother()
    {
        string created = Repository("src", "new");
        string existing = Repository("src", "old");
        Config(Projects((Spelled(existing), false)));
        ClaudeFolderTrust trust = Trust();
        trust.Trust(trust.Needs([created, existing]));

        FolderTrustOutcome outcome = trust.Undo();
        JsonObject projects = (JsonObject)Read()["projects"]!;

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Succeeded, Is.True, outcome.Message);
            Assert.That(projects.ContainsKey(Spelled(created)), Is.False);
            Assert.That(projects[Spelled(existing)]!["hasTrustDialogAccepted"]!.GetValue<bool>(), Is.False);
            Assert.That(trust.CanUndo, Is.False);
        });
    }

    [Test]
    public void Undo_KeepsARecordASessionHasWrittenIntoSince()
    {
        string created = Repository("src", "new");
        Config(new JsonObject());
        ClaudeFolderTrust trust = Trust();
        trust.Trust(trust.Needs([created]));
        JsonObject written = Read();
        ((JsonObject)written["projects"]![Spelled(created)]!)["lastSessionId"] = "a-session";
        File.WriteAllText(_config, written.ToJsonString());

        trust.Undo();

        Assert.That(Read()["projects"]![Spelled(created)]!["hasTrustDialogAccepted"]!.GetValue<bool>(), Is.False);
    }

    [Test]
    public void Needs_SpellsADriveInUpperCaseAsClaudeCodeDoes()
    {
        string main = Repository("src", "repo");
        Config(Projects((Spelled(main), true)));
        string lower = char.ToLowerInvariant(main[0]) + main[1..];

        Assert.That(Trust().Needs([lower]), Is.Empty, "a card may spell its folder with a lower-case drive");
    }

    [Test]
    public void Trust_LeavesARecordTheOwnerTrustedSinceTheListWasRead()
    {
        string main = Repository("src", "repo");
        Config(Projects((Spelled(main), true)));
        ClaudeFolderTrust trust = Trust();

        trust.Trust([new FolderTrustNeed(main, Spelled(main))]);
        trust.Undo();

        Assert.That(Read()["projects"]![Spelled(main)]!["hasTrustDialogAccepted"]!.GetValue<bool>(), Is.True,
            "his own Yes is never Theseus's to take back");
    }

    [Test]
    public void Undo_TakesBackWhatTwoTrustsSet()
    {
        string first = Repository("src", "one");
        string second = Repository("src", "two");
        Config(new JsonObject());
        ClaudeFolderTrust trust = Trust();
        trust.Trust(trust.Needs([first]));
        trust.Trust(trust.Needs([second]));

        trust.Undo();
        JsonObject projects = (JsonObject)Read()["projects"]!;

        Assert.Multiple(() =>
        {
            Assert.That(projects.ContainsKey(Spelled(first)), Is.False);
            Assert.That(projects.ContainsKey(Spelled(second)), Is.False);
        });
    }

    [Test]
    public void Trust_ChangesNothingWhenTheFileCannotBeRead()
    {
        string main = Repository("src", "repo");
        File.WriteAllText(_config, "{ not json");

        FolderTrustOutcome outcome = Trust().Trust([new FolderTrustNeed(main, Spelled(main))]);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Succeeded, Is.False);
            Assert.That(File.ReadAllText(_config), Is.EqualTo("{ not json"));
        });
    }

    private ClaudeFolderTrust Trust() => new(_config, _undo);

    private JsonObject Read() => (JsonObject)JsonNode.Parse(File.ReadAllText(_config))!;

    private void Config(JsonObject root) => File.WriteAllText(_config, root.ToJsonString());

    private static JsonObject Projects(params (string Key, bool Trusted)[] entries)
    {
        JsonObject projects = new JsonObject();

        foreach ((string? key, bool trusted) in entries)
        {
            projects[key] = new JsonObject { ["hasTrustDialogAccepted"] = trusted };
        }

        return new JsonObject { ["projects"] = projects };
    }

    private string Repository(params string[] parts)
    {
        string folder = Directory.CreateDirectory(Path.Combine([_root, .. parts])).FullName;
        Directory.CreateDirectory(Path.Combine(folder, ".git", "worktrees"));

        return folder;
    }

    private string Worktree(string main, params string[] parts)
    {
        string folder = Directory.CreateDirectory(Path.Combine([_root, .. parts])).FullName;
        string name = Path.GetFileName(Path.GetDirectoryName(folder))!;
        string gitDir = Directory.CreateDirectory(Path.Combine(main, ".git", "worktrees", name)).FullName;
        File.WriteAllText(Path.Combine(gitDir, "commondir"), "../..");
        File.WriteAllText(Path.Combine(folder, ".git"), $"gitdir: {gitDir}");

        return folder;
    }

    private static string Spelled(string path) => path.Replace('\\', '/').TrimEnd('/');
}
