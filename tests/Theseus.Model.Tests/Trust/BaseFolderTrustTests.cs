using System.Text.Json.Nodes;
using Theseus.Model.Settings;
using Theseus.Model.Trust;
using Theseus.Tests.ViewModels;

namespace Theseus.Tests.Trust;

/// <summary>
/// The base folders Theseus keeps trusted (objective 1.3f, Nigel 2026-11-27: "We want to have the base directories,
/// claude-hq, and work trusted, so that all subdirectories are also trusted"): one plain-folder record each, set once, never
/// a home folder, a drive's root, a holdout or a folder inside a repository, and taken back by Undo.
/// </summary>
[TestFixture]
public class BaseFolderTrustTests
{
    private string _root = null!;
    private string _config = null!;
    private string _undo = null!;
    private string _hq = null!;
    private string _projects = null!;
    private string _work = null!;
    private string _holdout = null!;
    private MemorySettingsStore _settings = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "theseus-base-" + Guid.NewGuid().ToString("N"));
        _config = Path.Combine(Directory.CreateDirectory(_root).FullName, "config.json");
        _undo = Path.Combine(_root, "undo.json");
        _hq = Directory.CreateDirectory(Path.Combine(_root, "hq")).FullName;
        Directory.CreateDirectory(Path.Combine(_hq, ".git"));
        _projects = Directory.CreateDirectory(Path.Combine(_hq, "Proposals")).FullName;
        _work = Directory.CreateDirectory(Path.Combine(_root, "work")).FullName;
        _holdout = Directory.CreateDirectory(Path.Combine(_root, "holdouts")).FullName;
        File.WriteAllText(_config, new JsonObject().ToJsonString());
        _settings = new MemorySettingsStore
        {
            Settings = TheseusSettings.Default with { ProjectsFolder = _projects, WorktreesFolder = _work, BaseFolders = [_hq, _work] },
        };
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    [Test]
    public void TheDefaults_AreTheProjectsFoldersRepository_AndTheWorktreesFolder()
    {
        Assert.That(BaseFolderTrust.Defaults(_settings.Settings), Is.EqualTo(new[] { _hq, _work }));
    }

    [Test]
    public void TheDefaults_LeaveOutAFolderThatIsNotSet()
    {
        Assert.That(BaseFolderTrust.Defaults(_settings.Settings with { WorktreesFolder = string.Empty }), Is.EqualTo(new[] { _hq }));
    }

    [Test]
    public void Keep_WritesOnePlainRecordForEachBaseFolder()
    {
        BaseTrustOutcome outcome = Base().Keep();

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Trusted, Is.EqualTo(new[] { Spelled(_hq), Spelled(_work) }));
            Assert.That(IsTrusted(Spelled(_hq)) && IsTrusted(Spelled(_work)), Is.True);
            Assert.That(Projects().Count, Is.EqualTo(2), "no record for any repository or worktree under them");
        });
    }

    [Test]
    public void Keep_WritesNoRecordForTheRepositoriesUnderABaseFolder()
    {
        string worktree = Directory.CreateDirectory(Path.Combine(_work, "feature", "repo")).FullName;
        File.WriteAllText(Path.Combine(worktree, ".git"), "gitdir: elsewhere");

        Base().Keep();

        Assert.That(Projects().Select(entry => entry.Key), Is.EquivalentTo(new[] { Spelled(_hq), Spelled(_work) }));
    }

    [Test]
    public void Keep_WritesOnlyWhatIsMissing()
    {
        Base().Keep();

        BaseTrustOutcome again = Base().Keep();

        Assert.That(again.Trusted, Is.Empty);
    }

    [Test]
    public void Keep_LeavesARecordTheOwnerGaveAlone()
    {
        JsonObject root = (JsonObject)JsonNode.Parse(File.ReadAllText(_config))!;
        root["projects"] = new JsonObject { [Spelled(_hq)] = new JsonObject { ["hasTrustDialogAccepted"] = true, ["allowedTools"] = new JsonArray("Bash") } };
        File.WriteAllText(_config, root.ToJsonString());

        BaseTrustOutcome outcome = Base().Keep();

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Trusted, Is.EqualTo(new[] { Spelled(_work) }));
            Assert.That(Projects()[Spelled(_hq)]?["allowedTools"]?.AsArray().Count, Is.EqualTo(1));
        });
    }

    [Test]
    public void Keep_BeforeAnyBaseFolderIsSet_WritesNothing()
    {
        _settings.Settings = _settings.Settings with { BaseFolders = null };

        Assert.Multiple(() =>
        {
            Assert.That(Base().Keep().Trusted, Is.Empty, "the defaults are not the consent until they are set");
            Assert.That(File.Exists(_undo), Is.False);
        });
    }

    [Test]
    public void Keep_WithNoBaseFolders_WritesNothing()
    {
        _settings.Settings = _settings.Settings with { BaseFolders = [] };

        BaseTrustOutcome outcome = Base().Keep();

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Trusted, Is.Empty);
            Assert.That(File.Exists(_undo), Is.False);
        });
    }

    [Test]
    public void Keep_NeverTrustsTheHomeFolder_OrAFolderHoldingIt()
    {
        string home = Directory.CreateDirectory(Path.Combine(_work, "me")).FullName;
        _settings.Settings = _settings.Settings with { BaseFolders = [home, _work] };

        BaseTrustOutcome outcome = new BaseFolderTrust(new ClaudeFolderTrust(_config, _undo), _settings, () => [], home).Keep();

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Trusted, Is.Empty);
            Assert.That(outcome.Refused, Is.EquivalentTo(new[] { home, _work }));
        });
    }

    [Test]
    public void Keep_NeverTrustsADrivesRoot()
    {
        string drive = Path.GetPathRoot(_root)!;
        _settings.Settings = _settings.Settings with { BaseFolders = [drive] };

        Assert.That(Base().Keep().Trusted, Is.Empty);
    }

    [Test]
    public void Keep_NeverTrustsAHoldout_AFolderInOne_OrAFolderHoldingOne()
    {
        string inside = Directory.CreateDirectory(Path.Combine(_holdout, "scenarios")).FullName;
        string holding = Directory.CreateDirectory(Path.Combine(_root, "holding")).FullName;
        string held = Directory.CreateDirectory(Path.Combine(holding, "checks")).FullName;
        _settings.Settings = _settings.Settings with { BaseFolders = [_holdout, inside, holding] };

        BaseTrustOutcome outcome = new BaseFolderTrust(new ClaudeFolderTrust(_config, _undo), _settings, () => [_holdout, held], Path.Combine(_root, "user")).Keep();

        Assert.That(outcome.Trusted, Is.Empty);
    }

    [Test]
    public void Keep_NeverTrustsAFolderNamedAsAHoldout()
    {
        string named = Directory.CreateDirectory(Path.Combine(_root, "repo" + Theseus.Model.Links.HomeRepo.HoldoutSuffix)).FullName;
        _settings.Settings = _settings.Settings with { BaseFolders = [named] };

        Assert.That(Base().Keep().Trusted, Is.Empty);
    }

    [Test]
    public void Keep_NeverTrustsAFolderInsideARepository_WhichWouldTrustTheRepositoryWhole()
    {
        _settings.Settings = _settings.Settings with { BaseFolders = [_projects] };

        BaseTrustOutcome outcome = Base().Keep();

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Trusted, Is.Empty);
            Assert.That(IsTrusted(Spelled(_hq)), Is.False);
        });
    }

    [Test]
    public void Add_RefusesAFolderThatMayNeverBeABaseFolder_AndAddsOneThatMay()
    {
        string other = Directory.CreateDirectory(Path.Combine(_root, "other")).FullName;
        BaseFolderTrust trust = Base();

        _settings.Settings = _settings.Settings with { BaseFolders = null };
        trust.Reset();

        Assert.Multiple(() =>
        {
            Assert.That(trust.Refusal(_projects), Does.Contain("inside the repository"));
            Assert.That(trust.Refusal(other), Is.Null);
            Assert.That(trust.Add(other), Is.True);
            Assert.That(trust.Folders, Is.EqualTo(new[] { _hq, _work, other }));
        });
    }

    [Test]
    public void SetDefaultsOnUpgrade_SetsThemOnce_ForAnInstallWithFoldersChosen()
    {
        _settings.Settings = _settings.Settings with { BaseFolders = null };
        BaseFolderTrust trust = Base();

        Assert.Multiple(() =>
        {
            Assert.That(trust.SetDefaultsOnUpgrade(), Is.True);
            Assert.That(_settings.Settings.BaseFolders, Is.EqualTo(new[] { _hq, _work }));
            Assert.That(trust.SetDefaultsOnUpgrade(), Is.False, "the banner is shown once");
        });
    }

    [Test]
    public void SetDefaultsOnUpgrade_DoesNothing_OnAnInstallWithNoFoldersChosen()
    {
        _settings.Settings = TheseusSettings.Default;

        Assert.Multiple(() =>
        {
            Assert.That(Base().SetDefaultsOnUpgrade(), Is.False);
            Assert.That(_settings.Settings.BaseFolders, Is.Null);
        });
    }

    [Test]
    public void Undo_TakesBackWhatItSet_AndEmptiesTheBaseFolders()
    {
        JsonObject root = (JsonObject)JsonNode.Parse(File.ReadAllText(_config))!;
        root["projects"] = new JsonObject { ["E:/owners-own"] = new JsonObject { ["hasTrustDialogAccepted"] = true } };
        File.WriteAllText(_config, root.ToJsonString());
        BaseFolderTrust trust = Base();
        trust.Keep();

        FolderTrustOutcome outcome = trust.Undo();

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Succeeded, Is.True, outcome.Message);
            Assert.That(IsTrusted(Spelled(_hq)) || IsTrusted(Spelled(_work)), Is.False);
            Assert.That(IsTrusted("E:/owners-own"), Is.True, "a record the owner gave himself is not Theseus's to take back");
            Assert.That(trust.Folders, Is.Empty, "otherwise the next start would trust them again");
            Assert.That(trust.Keep().Trusted, Is.Empty);
        });
    }

    [Test]
    public void TheExplanation_SaysWhatItWritesWhere_AndWhatItNeverTrusts()
    {
        string text = Base().Explanation();

        Assert.Multiple(() =>
        {
            Assert.That(text, Does.Contain(_config).And.Contain("hasTrustDialogAccepted = true"));
            Assert.That(text, Does.Contain("home folder").And.Contain("drive").And.Contain("holdout").And.Contain("repository"));
            Assert.That(text, Does.Contain("Undo"));
        });
    }

    [Test]
    public void KeepLaunch_AWorktreeUnderABaseFolderWhoseRecordIsFalse_IsLeftTrue_WithItsOtherFields()
    {
        string worktree = Worktree(Path.Combine(_work, "feature", "repo"));
        JsonObject root = (JsonObject)JsonNode.Parse(File.ReadAllText(_config))!;
        root["projects"] = new JsonObject { [Spelled(worktree)] = new JsonObject { ["hasTrustDialogAccepted"] = false, ["allowedTools"] = new JsonArray("Bash") } };
        File.WriteAllText(_config, root.ToJsonString());

        BaseTrustOutcome outcome = Base().KeepLaunch([Path.Combine(_work, "feature"), worktree]);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Failure, Is.Null);
            Assert.That(IsTrusted(Spelled(worktree)), Is.True);
            Assert.That(Projects()[Spelled(worktree)]?["allowedTools"]?.AsArray().Count, Is.EqualTo(1), "Claude Code's other fields are kept");
        });
    }

    [Test]
    public void KeepLaunch_AnAddedRepositoryUnderABaseFolder_IsTrustedByItsOwnRecord_AndAPlainFolderNeedsNone()
    {
        string plain = Directory.CreateDirectory(Path.Combine(_work, "feature")).FullName;
        string clone = Directory.CreateDirectory(Path.Combine(_work, "clones", "repo")).FullName;
        Directory.CreateDirectory(Path.Combine(clone, ".git"));

        BaseTrustOutcome outcome = Base().KeepLaunch([plain, clone]);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Trusted, Does.Contain(Spelled(clone)));
            Assert.That(IsTrusted(Spelled(clone)), Is.True);
            Assert.That(Projects().ContainsKey(Spelled(plain)), Is.False, "the base folder's record already covers a plain folder");
        });
    }

    [Test]
    public void KeepLaunch_NeverTrustsAFolderUnderNoBaseFolder()
    {
        string elsewhere = Directory.CreateDirectory(Path.Combine(_root, "elsewhere", "repo")).FullName;
        Directory.CreateDirectory(Path.Combine(elsewhere, ".git"));

        Base().KeepLaunch([elsewhere]);

        Assert.That(Projects().ContainsKey(Spelled(elsewhere)), Is.False);
    }

    [Test]
    public void KeepLaunch_NeverTrustsAHoldout_EvenUnderABaseFolder()
    {
        string holdout = Worktree(Path.Combine(_work, "holdouts", "scenarios"));
        string named = Worktree(Path.Combine(_work, "repo" + Theseus.Model.Links.HomeRepo.HoldoutSuffix));

        new BaseFolderTrust(new ClaudeFolderTrust(_config, _undo), _settings, () => [Path.Combine(_work, "holdouts")], Path.Combine(_root, "user"))
            .KeepLaunch([holdout, named]);

        Assert.Multiple(() =>
        {
            Assert.That(Projects().ContainsKey(Spelled(holdout)), Is.False);
            Assert.That(Projects().ContainsKey(Spelled(named)), Is.False);
        });
    }

    [Test]
    public void Undo_TakesBackTheRecordsSetForLaunches()
    {
        string turnedOn = Worktree(Path.Combine(_work, "one", "repo"));
        string created = Worktree(Path.Combine(_work, "two", "repo"));
        JsonObject root = (JsonObject)JsonNode.Parse(File.ReadAllText(_config))!;
        root["projects"] = new JsonObject { [Spelled(turnedOn)] = new JsonObject { ["hasTrustDialogAccepted"] = false, ["allowedTools"] = new JsonArray() } };
        File.WriteAllText(_config, root.ToJsonString());
        BaseFolderTrust trust = Base();
        trust.KeepLaunch([turnedOn, created]);
        Assert.That(IsTrusted(Spelled(turnedOn)) && IsTrusted(Spelled(created)), Is.True, "set by the launch");

        FolderTrustOutcome outcome = trust.Undo();

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Succeeded, Is.True, outcome.Message);
            Assert.That(IsTrusted(Spelled(turnedOn)), Is.False);
            Assert.That(Projects().ContainsKey(Spelled(created)), Is.False);
        });
    }

    // A linked worktree: its .git is a file, so Claude Code keys and walks it as its own working tree.
    private static string Worktree(string path)
    {
        string folder = Directory.CreateDirectory(path).FullName;
        File.WriteAllText(Path.Combine(folder, ".git"), "gitdir: elsewhere");

        return folder;
    }

    private BaseFolderTrust Base() => new(new ClaudeFolderTrust(_config, _undo), _settings, () => [_holdout], Path.Combine(_root, "user"));

    private JsonObject Projects() => JsonNode.Parse(File.ReadAllText(_config))?["projects"] as JsonObject ?? [];

    private bool IsTrusted(string key) => Projects()[key]?["hasTrustDialogAccepted"]?.GetValue<bool>() == true;

    private static string Spelled(string path)
    {
        string forward = path.Replace('\\', '/').TrimEnd('/');

        return char.ToUpperInvariant(forward[0]) + forward[1..];
    }
}
