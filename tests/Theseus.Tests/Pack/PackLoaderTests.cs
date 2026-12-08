using Theseus.Core.Pack;

namespace Theseus.Tests.Pack;

[TestFixture]
public class PackLoaderTests
{
    private const string Run = """{ "name": "run", "command": "tool" }""";

    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-pack-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Load_IsNoneWhenNoDirectoryIsConfigured(string? directory)
    {
        Assert.That(PackLoader.Load(directory), Is.SameAs(PackBinding.None.Instance));
    }

    [Test]
    public void Load_ReportsADirectoryThatDoesNotExist()
    {
        string missing = Path.Combine(_directory, "absent");

        PackError error = SingleError(PackLoader.Load(missing));

        Assert.That(error.JsonPath, Is.EqualTo("$"));
        Assert.That(error.Message, Does.Contain("does not exist"));
    }

    [Test]
    public void Load_ReportsARelativeDirectory()
    {
        PackError error = SingleError(PackLoader.Load(Path.Combine("relative", "pack")));

        Assert.That(error.Message, Does.Contain("absolute"));
    }

    [Test]
    public void Load_ReportsTheConfiguredDirectoryInTheInvalidBinding()
    {
        string missing = Path.Combine(_directory, "absent");

        PackBinding.Invalid invalid = (PackBinding.Invalid)PackLoader.Load(missing);

        Assert.That(invalid.Directory, Is.EqualTo(missing));
    }

    [Test]
    public void Load_ReportsAMissingManifest()
    {
        PackError error = SingleError(PackLoader.Load(TestPacks.Folder("invalid-missing-manifest")));

        Assert.That(error.Message, Does.Contain("pack.json"));
    }

    [Test]
    public void Load_ReportsAManifestThatIsNotValidJson()
    {
        PackError error = SingleError(PackLoader.Load(TestPacks.Folder("invalid-bad-json")));

        Assert.That(error.JsonPath, Is.EqualTo("$"));
        Assert.That(error.Message, Does.Contain("not valid JSON"));
    }

    [Test]
    public void Load_ReportsAManifestThatIsNotAnObject()
    {
        PackError error = SingleError(LoadJson("[1, 2]"));

        Assert.That(error.JsonPath, Is.EqualTo("$"));
    }

    [Test]
    public void Load_ReportsAnUnsupportedSchemaNamingTheSupportedOne()
    {
        PackError error = SingleError(PackLoader.Load(TestPacks.Folder("invalid-bad-schema")));

        Assert.That(error.JsonPath, Is.EqualTo("$.schema"));
        Assert.That(error.Message, Does.Contain("supported schema is 1"));
    }

    [Test]
    public void Load_ReportsAMissingSchema()
    {
        PackError error = SingleError(LoadJson("""{ "name": "p" }"""));

        Assert.That(error.JsonPath, Is.EqualTo("$.schema"));
    }

    [Test]
    public void Load_ReportsASchemaGivenAsAString()
    {
        PackError error = SingleError(LoadJson("""{ "schema": "1", "name": "p" }"""));

        Assert.That(error.JsonPath, Is.EqualTo("$.schema"));
    }

    [Test]
    public void Load_ReportsAMissingName()
    {
        PackError error = SingleError(LoadJson("""{ "schema": 1 }"""));

        Assert.That(error.JsonPath, Is.EqualTo("$.name"));
    }

    [Test]
    public void Load_ReportsAnEmptyName()
    {
        PackError error = SingleError(LoadJson("""{ "schema": 1, "name": " " }"""));

        Assert.That(error.JsonPath, Is.EqualTo("$.name"));
    }

    [Test]
    public void Load_AcceptsAManifestWithOnlySchemaAndName()
    {
        PackManifest manifest = Loaded(LoadJson("""{ "schema": 1, "name": "minimal" }"""));

        Assert.That(manifest.Name, Is.EqualTo("minimal"));
        Assert.That(manifest.Launcher, Is.Null);
        Assert.That(manifest.Actions, Is.Empty);
    }

    [Test]
    public void Load_ReportsUnknownPropertiesAtTheTopAndInsideEntriesTogether()
    {
        IReadOnlyList<PackError> errors = Errors(PackLoader.Load(TestPacks.Folder("invalid-unknown-property")));

        Assert.That(errors.Select(error => error.JsonPath),
            Is.EquivalentTo(new[] { "$.action", "$.locks[0].comandPatterns" }));
    }

    [Test]
    public void Load_ReportsAnUnknownPropertyInsideTheLauncher()
    {
        PackError error = SingleError(Manifest("""
            "launcher": { "command": "tool", "arguments": [] }
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.launcher.arguments"));
    }

    [TestCase("launcher", """{ "args": [] }""", "$.launcher.command")]
    [TestCase("eventSources", """[ { "name": "s" } ]""", "$.eventSources[0].command")]
    [TestCase("actions", """[ { "name": "a", "command": "" } ]""", "$.actions[0].command")]
    [TestCase("guards", """[ { "name": "g", "event": "Stop", "command": "  " } ]""", "$.guards[0].command")]
    public void Load_ReportsAMissingOrEmptyCommand(string section, string value, string expectedPath)
    {
        PackError error = SingleError(Manifest($"\"{section}\": {value}"));

        Assert.That(error.JsonPath, Is.EqualTo(expectedPath));
    }

    [Test]
    public void Load_LeavesABareCommandForPathToResolve()
    {
        PackManifest manifest = Loaded(Manifest("""
            "actions": [ { "name": "run", "command": "some-tool-not-installed" } ]
            """));

        Assert.That(manifest.Actions[0].Command, Is.EqualTo("some-tool-not-installed"));
    }

    [Test]
    public void Load_ReportsARootedCommand()
    {
        PackError error = SingleError(PackLoader.Load(TestPacks.Folder("invalid-rooted-path")));

        Assert.That(error.JsonPath, Is.EqualTo("$.actions[0].command"));
        Assert.That(error.Message, Does.Contain("rooted"));
    }

    [TestCase(@"C:\scripts\run.ps1")]
    [TestCase("/scripts/run.ps1")]
    [TestCase(@"\\server\share\run.ps1")]
    public void Load_ReportsARootedArgument(string argument)
    {
        string json = System.Text.Json.JsonSerializer.Serialize(argument);

        PackError error = SingleError(Manifest($$"""
            "actions": [ { "name": "run", "command": "tool", "args": ["-File", {{json}}] } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.actions[0].args[1]"));
    }

    [Test]
    public void Load_ReportsAnArgumentThatEscapesTheRoot()
    {
        PackError error = SingleError(PackLoader.Load(TestPacks.Folder("invalid-escaping-path")));

        Assert.That(error.JsonPath, Is.EqualTo("$.eventSources[0].args[1]"));
        Assert.That(error.Message, Does.Contain("escapes"));
    }

    [Test]
    public void Load_ReportsACommandThatEscapesTheRoot()
    {
        PackError error = SingleError(Manifest("""
            "launcher": { "command": "../outside/run.exe" }
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.launcher.command"));
    }

    [Test]
    public void Load_ReportsAMissingScriptNamingTheResolvedPath()
    {
        string root = TestPacks.Folder("invalid-missing-script");

        PackError error = SingleError(PackLoader.Load(root));

        Assert.That(error.JsonPath, Is.EqualTo("$.guards[0].args[1]"));
        Assert.That(error.Message, Does.Contain(Path.Combine(root, "guards", "Absent.ps1")));
    }

    [Test]
    public void Load_ResolvesScriptPathsToAbsolutePathsInsideTheRoot()
    {
        WriteScript("scripts/run.ps1");

        PackManifest manifest = Loaded(Manifest("""
            "actions": [ { "name": "run", "command": "tool", "args": ["-File", "scripts/run.ps1"] } ]
            """));

        Assert.That(manifest.Actions[0].Arguments,
            Is.EqualTo(new[] { "-File", Path.Combine(_directory, "scripts", "run.ps1") }));
    }

    [Test]
    public void Load_TreatsAnExistingFileNamedWithoutASeparatorAsAPath()
    {
        WriteScript("run.cmd");

        PackManifest manifest = Loaded(Manifest("""
            "actions": [ { "name": "run", "command": "run.cmd" } ]
            """));

        Assert.That(manifest.Actions[0].Command, Is.EqualTo(Path.Combine(_directory, "run.cmd")));
    }

    [Test]
    public void Load_LeavesOptionsAndUrlsInArgumentsAlone()
    {
        PackManifest manifest = Loaded(Manifest("""
            "actions": [ { "name": "run", "command": "tool", "args": ["--mode=a/b", "https://example.invalid/x", "plain"] } ]
            """));

        Assert.That(manifest.Actions[0].Arguments,
            Is.EqualTo(new[] { "--mode=a/b", "https://example.invalid/x", "plain" }));
    }

    [Test]
    public void Load_ReportsDuplicateNamesWithinASectionIgnoringCase()
    {
        PackError error = SingleError(Manifest("""
            "actions": [ { "name": "run", "command": "tool" }, { "name": "RUN", "command": "tool" } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.actions[1].name"));
    }

    [Test]
    public void Load_AllowsTheSameNameInDifferentSections()
    {
        PackManifest manifest = Loaded(Manifest($$"""
            "actions": [ {{Run}} ],
            "eventSources": [ {{Run}} ]
            """));

        Assert.That(manifest.EventSources[0].Name, Is.EqualTo(manifest.Actions[0].Name));
    }

    [TestCase("has space")]
    [TestCase("slash/name")]
    [TestCase("colon:name")]
    public void Load_ReportsANameWithCharactersOutsideTheAllowedSet(string name)
    {
        PackError error = SingleError(Manifest($$"""
            "locks": [ { "name": "{{name}}", "commandPatterns": ["x"] } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.locks[0].name"));
    }

    [Test]
    public void Load_AcceptsLettersDigitsDotDashAndUnderscoreInNames()
    {
        PackManifest manifest = Loaded(Manifest("""
            "locks": [ { "name": "Shared_stack-2.v1", "commandPatterns": ["x"] } ]
            """));

        Assert.That(manifest.Locks[0].Name, Is.EqualTo("Shared_stack-2.v1"));
    }

    [Test]
    public void Load_ReportsAnUnsupportedGuardEvent()
    {
        PackError error = SingleError(Manifest("""
            "guards": [ { "name": "g", "event": "PreCompact", "command": "tool" } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.guards[0].event"));
        Assert.That(error.Message, Does.Contain("PreToolUse"));
    }

    [TestCase("PreToolUse")]
    [TestCase("PostToolUse")]
    [TestCase("UserPromptSubmit")]
    [TestCase("Stop")]
    [TestCase("SessionStart")]
    public void Load_AcceptsEverySupportedGuardEvent(string hookEvent)
    {
        PackManifest manifest = Loaded(Manifest($$"""
            "guards": [ { "name": "g", "event": "{{hookEvent}}", "command": "tool" } ]
            """));

        Assert.That(manifest.Guards[0].Event, Is.EqualTo(hookEvent));
    }

    [Test]
    public void Load_ReportsAMissingGuardEvent()
    {
        PackError error = SingleError(Manifest("""
            "guards": [ { "name": "g", "command": "tool" } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.guards[0].event"));
    }

    [Test]
    public void Load_ReportsAGuardMatcherThatIsNotARegularExpression()
    {
        PackError error = SingleError(Manifest("""
            "guards": [ { "name": "g", "event": "PreToolUse", "matcher": "Bash(", "command": "tool" } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.guards[0].matcher"));
    }

    [Test]
    public void Load_LeavesTheMatcherNullWhenAGuardHasNone()
    {
        PackManifest manifest = Loaded(Manifest("""
            "guards": [ { "name": "g", "event": "Stop", "command": "tool" } ]
            """));

        Assert.That(manifest.Guards[0].Matcher, Is.Null);
    }

    [Test]
    public void Load_DefaultsTheActionTimeoutToSixtySeconds()
    {
        PackManifest manifest = Loaded(Manifest($"\"actions\": [ {Run} ]"));

        Assert.That(manifest.Actions[0].Timeout, Is.EqualTo(TimeSpan.FromSeconds(60)));
    }

    [TestCase("0")]
    [TestCase("3601")]
    [TestCase("-5")]
    [TestCase("1.5")]
    [TestCase("\"10\"")]
    public void Load_ReportsAnActionTimeoutOutsideOneToThreeThousandSixHundredSeconds(string timeout)
    {
        PackError error = SingleError(Manifest($$"""
            "actions": [ { "name": "a", "command": "tool" }, { "name": "b", "command": "tool", "timeoutSeconds": {{timeout}} } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.actions[1].timeoutSeconds"));
    }

    [TestCase(1)]
    [TestCase(3600)]
    public void Load_AcceptsAnActionTimeoutAtTheBounds(int seconds)
    {
        PackManifest manifest = Loaded(Manifest($$"""
            "actions": [ { "name": "a", "command": "tool", "timeoutSeconds": {{seconds}} } ]
            """));

        Assert.That(manifest.Actions[0].Timeout, Is.EqualTo(TimeSpan.FromSeconds(seconds)));
    }

    [Test]
    public void Load_ReportsAStageHoldingAnUndeclaredLock()
    {
        PackError error = SingleError(Manifest("""
            "locks": [ { "name": "stack", "commandPatterns": ["up"] } ],
            "stages": [ { "name": "Walk", "holdsLocks": ["stack", "database"] } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.stages[0].holdsLocks[1]"));
    }

    [Test]
    public void Load_MatchesHeldLocksToDeclaredLocksIgnoringCase()
    {
        PackManifest manifest = Loaded(Manifest("""
            "locks": [ { "name": "stack", "commandPatterns": ["up"] } ],
            "stages": [ { "name": "Walk", "holdsLocks": ["Stack"] } ]
            """));

        Assert.That(manifest.Stages[0].HoldsLocks, Is.EqualTo(new[] { "Stack" }));
    }

    [Test]
    public void Load_ReportsALockPatternThatIsNotARegularExpression()
    {
        PackError error = SingleError(Manifest("""
            "locks": [ { "name": "stack", "commandPatterns": ["up", "[unclosed"] } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.locks[0].commandPatterns[1]"));
    }

    [Test]
    public void Load_ReportsAnEmptyLockPattern()
    {
        PackError error = SingleError(Manifest("""
            "locks": [ { "name": "stack", "commandPatterns": [""] } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.locks[0].commandPatterns[0]"));
    }

    [TestCase("""{ "name": "stack" }""")]
    [TestCase("""{ "name": "stack", "commandPatterns": [] }""")]
    public void Load_ReportsALockWithNoPatterns(string lockJson)
    {
        PackError error = SingleError(Manifest($"\"locks\": [ {lockJson} ]"));

        Assert.That(error.JsonPath, Is.EqualTo("$.locks[0].commandPatterns"));
    }

    [TestCase(@"C:\notes\walk.md")]
    [TestCase("/notes/walk.md")]
    public void Load_ReportsARootedFactPath(string fact)
    {
        string json = System.Text.Json.JsonSerializer.Serialize(fact);

        PackError error = SingleError(Manifest($$"""
            "stages": [ { "name": "Walk", "facts": { "entry": {{json}} } } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.stages[0].facts.entry"));
    }

    [Test]
    public void Load_ReportsAFactPathThatEscapesTheRoot()
    {
        PackError error = SingleError(Manifest("""
            "stages": [ { "name": "Walk", "facts": { "entry": "notes/../../walk.md" } } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.stages[0].facts.entry"));
    }

    [Test]
    public void Load_KeepsFactsAsWrittenEvenWhenThePathDoesNotExist()
    {
        PackManifest manifest = Loaded(Manifest("""
            "stages": [ { "name": "Walk", "facts": { "entry": "stages/absent.md", "colour": "blue" } } ]
            """));

        Assert.That(manifest.Stages[0].Facts["entry"], Is.EqualTo("stages/absent.md"));
        Assert.That(manifest.Stages[0].Facts["colour"], Is.EqualTo("blue"));
    }

    [Test]
    public void Load_ReportsAFactThatIsNotAString()
    {
        PackError error = SingleError(Manifest("""
            "stages": [ { "name": "Walk", "facts": { "weight": 3 } } ]
            """));

        Assert.That(error.JsonPath, Is.EqualTo("$.stages[0].facts.weight"));
    }

    [Test]
    public void Load_ReportsASectionThatIsNotAnArray()
    {
        PackError error = SingleError(Manifest($"\"actions\": {Run}"));

        Assert.That(error.JsonPath, Is.EqualTo("$.actions"));
    }

    [Test]
    public void Load_ReportsEveryErrorInOneGo()
    {
        IReadOnlyList<PackError> errors = Errors(LoadJson("""
            {
              "schema": 2,
              "name": "",
              "launcher": { "command": "C:/tools/launch.exe" },
              "actions": [ { "name": "a", "command": "tool", "timeoutSeconds": 0, "extra": true } ],
              "guards": [ { "name": "g", "event": "Nope", "command": "tool" } ],
              "stages": [ { "name": "Walk", "holdsLocks": ["ghost"] } ],
              "locks": [ { "name": "stack", "commandPatterns": ["("] } ]
            }
            """));

        Assert.That(errors.Select(error => error.JsonPath), Is.EquivalentTo(new[]
        {
            "$.schema",
            "$.name",
            "$.launcher.command",
            "$.actions[0].extra",
            "$.actions[0].timeoutSeconds",
            "$.guards[0].event",
            "$.stages[0].holdsLocks[0]",
            "$.locks[0].commandPatterns[0]",
        }));
    }

    [Test]
    public void Load_ReadsTheSyntheticPack()
    {
        string root = TestPacks.Folder("synthetic");

        PackManifest manifest = Loaded(PackLoader.Load(root));

        Assert.That(manifest.Root, Is.EqualTo(Path.GetFullPath(root)));
        Assert.That(manifest.Name, Is.EqualTo("synthetic"));
        Assert.That(manifest.Launcher!.Arguments[^1], Is.EqualTo(Path.Combine(manifest.Root, "launch", "Start-Session.ps1")));
        Assert.That(manifest.EventSources.Select(source => source.Name), Is.EqualTo(new[] { "echo", "stubborn" }));
        Assert.That(manifest.Actions.Single(action => action.Name == "slow").Timeout, Is.EqualTo(TimeSpan.FromSeconds(1)));
        Assert.That(manifest.Guards.Single().Matcher, Is.EqualTo("Bash|PowerShell"));
        Assert.That(manifest.Stages.Single().HoldsLocks, Is.EqualTo(new[] { "shared-stack" }));
        Assert.That(manifest.Locks.Single().CommandPatterns, Is.EqualTo(new[] { "docker compose .* up" }));
    }

    private PackBinding Manifest(string sections) =>
        LoadJson($$"""{ "schema": 1, "name": "p", {{sections}} }""");

    private PackBinding LoadJson(string json)
    {
        File.WriteAllText(Path.Combine(_directory, PackLoader.ManifestFileName), json);
        return PackLoader.Load(_directory);
    }

    private void WriteScript(string relativePath)
    {
        string path = Path.Combine(_directory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "exit 0");
    }

    private static PackManifest Loaded(PackBinding binding)
    {
        Assert.That(binding, Is.TypeOf<PackBinding.Loaded>(), () => Describe(binding));
        return ((PackBinding.Loaded)binding).Manifest;
    }

    private static IReadOnlyList<PackError> Errors(PackBinding binding)
    {
        Assert.That(binding, Is.TypeOf<PackBinding.Invalid>());
        return ((PackBinding.Invalid)binding).Errors;
    }

    private static PackError SingleError(PackBinding binding)
    {
        IReadOnlyList<PackError> errors = Errors(binding);
        Assert.That(errors, Has.Count.EqualTo(1), () => Describe(binding));
        return errors[0];
    }

    private static string Describe(PackBinding binding) =>
        binding is PackBinding.Invalid invalid
            ? string.Join(Environment.NewLine, invalid.Errors.Select(error => $"{error.JsonPath}: {error.Message}"))
            : binding.ToString();
}
