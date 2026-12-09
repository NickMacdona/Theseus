using System.Text.Json;
using Theseus.Core.Abstractions;
using Theseus.Core.Domain;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;

namespace Theseus.Tests.Launching;

[TestFixture]
public class LaunchComposerTests
{
    private const string Card = "contact-forms";
    private const string SessionId = "3f2b1c40-9d5e-4a10-8b77-2c9e1d4a55aa";
    private const string ParentSessionId = "99999999-2222-3333-4444-555555555555";
    private const string LaunchId = "0123456789abcdef0123456789abcdef";
    private const string HookPath = @"C:\Program Files\Theseus\Theseus.Hook.exe";

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private string _data = string.Empty;
    private TheseusPaths _paths = null!;
    private LaunchComposer _composer = null!;

    [SetUp]
    public void SetUp()
    {
        _data = Path.Combine(Path.GetTempPath(), $"theseus-compose-{Guid.NewGuid():N}");
        _paths = new TheseusPaths(_data, Path.Combine(_data, "claude-home"));
        _composer = new LaunchComposer(_paths, HookPath, new FixedClock(Now));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    [Test]
    public void Compose_WithNoContributors_LaunchesWhatWasDraftedPlusTheBoardsOwnAdditions()
    {
        LaunchSpec drafted = Spec() with { McpConfig = "{}", PromptIfReminted = "Read the handoff." };

        LaunchSpec composed = _composer.Compose(new LaunchDraft(drafted, Card, LaunchId), []);

        Assert.That(composed with { SettingsPath = null, Environment = drafted.Environment, AddDirectories = drafted.AddDirectories },
            Is.EqualTo(drafted), "nothing but the settings file and the environment may differ");
        Assert.That(composed.AddDirectories, Is.EqualTo(drafted.AddDirectories));
    }

    [Test]
    public void Compose_AlwaysNamesTheCardTheLaunchAndTheDataFolderInTheEnvironment()
    {
        LaunchSpec composed = _composer.Compose(new LaunchDraft(Spec(), Card, LaunchId), []);

        Assert.That(composed.Environment, Is.EquivalentTo(new Dictionary<string, string>
        {
            ["THESEUS_CARD"] = Card,
            ["THESEUS_LAUNCH"] = LaunchId,
            ["THESEUS_DATA"] = _data,
        }));
    }

    [Test]
    public void Compose_WritesTheSettingsFileForTheLaunchAndPointsTheSpecAtIt()
    {
        LaunchSpec composed = _composer.Compose(new LaunchDraft(Spec(), Card, LaunchId), []);

        Assert.Multiple(() =>
        {
            Assert.That(composed.SettingsPath, Is.EqualTo(Path.Combine(_paths.LaunchSettingsDirectory, $"{LaunchId}.json")));
            Assert.That(File.ReadAllText(composed.SettingsPath!), Is.EqualTo(PerLaunchSettings.Json(HookPath, [])));
        });
    }

    [Test]
    public void Compose_IndexesTheSessionUnderItsCard()
    {
        _composer.Compose(new LaunchDraft(Spec(), Card, LaunchId), []);

        Assert.That(new SessionIndex(_paths.SessionIndexDirectory).Find(SessionId),
            Is.EqualTo(new SessionIndexEntry(SessionId, Card, LaunchId, HooksRegistered: true, Now)));
    }

    [Test]
    public void Compose_AppliesWhatContributorsAddInOrder()
    {
        LaunchSpec composed = _composer.Compose(new LaunchDraft(Spec(), Card, LaunchId),
        [
            new Contributor(draft =>
            {
                draft.Environment["SAMPLE_ROLE"] = "builder";
                draft.Hooks.Add(new LaunchHook("PreToolUse", "Bash", "guard.exe"));
                draft.AddDirectories.Add(@"C:\work\other");
                draft.OpeningFacts.Add("This card is contact-forms.");
            }),
            new Contributor(draft =>
            {
                draft.WorkingDirectory = @"C:\work\worktree";
                draft.Wrapper = new LaunchWrapper("wrapper.exe", ["-Quiet"]);
                draft.OpeningFacts.Add("Its branch is sample/branch.");
            }),
        ]);

        using JsonDocument settings = JsonDocument.Parse(File.ReadAllText(composed.SettingsPath!));

        Assert.Multiple(() =>
        {
            Assert.That(composed.Environment["SAMPLE_ROLE"], Is.EqualTo("builder"));
            Assert.That(composed.Environment, Has.Count.EqualTo(4));
            Assert.That(composed.AddDirectories, Is.EqualTo(new[] { @"C:\work\repo\Core", @"C:\work\other" }));
            Assert.That(composed.WorkingDirectory, Is.EqualTo(@"C:\work\worktree"));
            Assert.That(composed.Wrapper!.Command, Is.EqualTo("wrapper.exe"));
            Assert.That(composed.Wrapper.Arguments, Is.EqualTo(new[] { "-Quiet" }));
            Assert.That(composed.Prompt, Is.EqualTo(
                $"Carry on.{Environment.NewLine}{Environment.NewLine}This card is contact-forms.{Environment.NewLine}Its branch is sample/branch."));
            Assert.That(settings.RootElement.GetProperty("hooks").GetProperty("PreToolUse")[0].GetProperty("matcher").GetString(),
                Is.EqualTo("Bash"));
        });
    }

    [Test]
    public void Compose_AppendsTheFactsToTheOpeningARemintWouldUseToo()
    {
        LaunchSpec drafted = Spec(LaunchMode.Resume) with { PromptIfReminted = "Read the handoff." };

        LaunchSpec composed = _composer.Compose(new LaunchDraft(drafted, Card, LaunchId),
            [new Contributor(draft => draft.OpeningFacts.Add("A fact."))]);

        Assert.That(composed.PromptIfReminted, Is.EqualTo($"Read the handoff.{Environment.NewLine}{Environment.NewLine}A fact."));
    }

    [Test]
    public void Compose_OpensWithTheFactsAloneWhenThereIsNoOpening()
    {
        LaunchSpec composed = _composer.Compose(new LaunchDraft(Spec() with { Prompt = string.Empty }, Card, LaunchId),
            [new Contributor(draft => draft.OpeningFacts.Add("A fact."))]);

        Assert.That(composed.Prompt, Is.EqualTo("A fact."));
    }

    [Test]
    public void Compose_CarriesAForkThroughToTheSpec()
    {
        LaunchSpec composed = _composer.Compose(new LaunchDraft(Spec(), Card, LaunchId),
            [new Contributor(draft => draft.ForkFromSessionId = ParentSessionId)]);

        Assert.That(composed.ForkFromSessionId, Is.EqualTo(ParentSessionId));
    }

    [Test]
    public void Compose_RefusesALaunchThatIsBothAResumeAndAFork()
    {
        LaunchDraft draft = new(Spec(LaunchMode.Resume), Card, LaunchId) { ForkFromSessionId = ParentSessionId };

        Assert.That(() => _composer.Compose(draft, []),
            Throws.InvalidOperationException.With.Message.Contains(ParentSessionId));
    }

    [TestCase("THESEUS_CARD")]
    [TestCase("THESEUS_LAUNCH")]
    [TestCase("theseus_data")]
    public void Compose_RefusesAContributorThatSetsAVariableTheBoardOwns(string name)
    {
        Assert.That(
            () => _composer.Compose(new LaunchDraft(Spec(), Card, LaunchId),
                [new Contributor(draft => draft.Environment[name] = "elsewhere")]),
            Throws.InvalidOperationException.With.Message.Contains(nameof(Contributor)));
    }

    [Test]
    public void Compose_RefusesASessionIdThatCannotBeIndexed()
    {
        Assert.That(() => _composer.Compose(new LaunchDraft(Spec() with { SessionId = "not-a-session" }, Card, LaunchId), []),
            Throws.InvalidOperationException);
    }

    [Test]
    public void Compose_ClearsAwaySettingsFilesOlderThanTheRetentionPeriod()
    {
        Directory.CreateDirectory(_paths.LaunchSettingsDirectory);
        string old = Path.Combine(_paths.LaunchSettingsDirectory, "old.json");
        string recent = Path.Combine(_paths.LaunchSettingsDirectory, "recent.json");
        File.WriteAllText(old, "{}");
        File.WriteAllText(recent, "{}");
        File.SetLastWriteTimeUtc(old, (Now - PerLaunchSettings.Retention - TimeSpan.FromDays(1)).UtcDateTime);
        File.SetLastWriteTimeUtc(recent, (Now - PerLaunchSettings.Retention + TimeSpan.FromDays(1)).UtcDateTime);

        _composer.Compose(new LaunchDraft(Spec(), Card, LaunchId), []);

        Assert.That(File.Exists(old), Is.False);
        Assert.That(File.Exists(recent), Is.True);
    }

    [Test]
    public void Compose_GivesContributorsTheWorkstreamBeingLaunchedAndTheShippedHookPath()
    {
        Workstream card = new(Card, "Contact form validation", "#208DD7", false, @"C:\work\repo", [], "Carry on.", 0, "Doing",
            false, false, false, null, ["SAMPLE-7"], null, DateTimeOffset.UnixEpoch);
        Seen seen = new();

        _composer.Compose(new LaunchDraft(Spec(), card, LaunchId), [seen]);

        Assert.That((seen.Workstream, seen.CardKey, seen.HookExecutablePath), Is.EqualTo((card, Card, HookPath)));
    }

    [Test]
    public void Draft_SaysWhyWhenItsWorkstreamOrHookPathIsReadButWasNeverGiven()
    {
        LaunchDraft draft = new(Spec(), Card, LaunchId);

        Assert.Multiple(() =>
        {
            Assert.That(() => draft.Workstream, Throws.InvalidOperationException.With.Message.Contains("without its workstream"));
            Assert.That(() => draft.HookExecutablePath, Throws.InvalidOperationException.With.Message.Contains("once the launch is being composed"));
        });
    }

    [Test]
    public void HookBeside_NamesTheHookInTheLaunchersFolder()
    {
        Assert.That(LaunchComposer.HookBeside(@"C:\data\launcher\1.0\Theseus.Launcher.exe"),
            Is.EqualTo(@"C:\data\launcher\1.0\Theseus.Hook.exe"));
    }

    private sealed class Seen : ILaunchContributor
    {
        public Workstream? Workstream { get; private set; }

        public string? CardKey { get; private set; }

        public string? HookExecutablePath { get; private set; }

        public void Contribute(LaunchDraft draft)
        {
            Workstream = draft.Workstream;
            CardKey = draft.CardKey;
            HookExecutablePath = draft.HookExecutablePath;
        }
    }

    private static LaunchSpec Spec(LaunchMode mode = LaunchMode.FirstRun) =>
        new(SessionId, mode, @"C:\claude.exe", @"C:\work\repo", "Contact form validation", "Carry on.",
            [@"C:\work\repo\Core"]);

    private sealed class Contributor(Action<LaunchDraft> contribute) : ILaunchContributor
    {
        public void Contribute(LaunchDraft draft) => contribute(draft);
    }

    private sealed class FixedClock(DateTimeOffset now) : ISystemClock
    {
        public DateTimeOffset UtcNow { get; } = now;
    }
}
