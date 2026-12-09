using System.Text.Json.Nodes;
using Theseus.Core.Abstractions;
using Theseus.Core.Launching;
using Theseus.Core.Pack;
using Theseus.Tests.Pack;

namespace Theseus.Tests.PackLaunch;

[TestFixture]
public class GuardHookTests
{
    private const string Root = @"C:\packs\sample";

    [Test]
    public void For_QuotesAPathWithASpaceAndWritesItWithForwardSlashes()
    {
        PackGuard guard = Guard("powershell", "-NoProfile", "-File", @"C:\packs\sample\guards\with space\Refuse.ps1");

        Assert.That(GuardCommandLine.For(guard),
            Is.EqualTo("powershell -NoProfile -File \"C:/packs/sample/guards/with space/Refuse.ps1\""));
    }

    [Test]
    public void For_QuotesACommandWhosePathHasASpace()
    {
        PackGuard guard = Guard(@"C:\packs\sample\bin dir\guard.exe", "--strict");

        Assert.That(GuardCommandLine.For(guard), Is.EqualTo("\"C:/packs/sample/bin dir/guard.exe\" --strict"));
    }

    [Test]
    public void For_LeavesAPlainWordAloneAndQuotesABackslashInAnyOtherValue()
    {
        Assert.That(GuardCommandLine.For(Guard("guard", "--mode", "strict", @"a\b")), Is.EqualTo("guard --mode strict \"a\\b\""));
    }

    [Test]
    public void For_RefusesAValueEndingInABackslash()
    {
        Assert.That(() => GuardCommandLine.For(Guard("guard", @"a\")), Throws.InvalidOperationException.With.Message.Contain("closing backslash"));
    }

    [Test]
    public void For_QuotesAnEmptyArgument()
    {
        Assert.That(GuardCommandLine.For(Guard("guard", string.Empty)), Is.EqualTo("guard \"\""));
    }

    [TestCase("say \"hi\"", "\"")]
    [TestCase("100%", "%")]
    [TestCase("$HOME", "$")]
    [TestCase("a`b", "`")]
    public void For_RefusesACharacterAShellWouldExpand(string argument, string character)
    {
        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => GuardCommandLine.For(Guard("guard", argument)))!;

        Assert.That(thrown.Message, Does.Contain("'refuse'").And.Contain($"'{character}'"));
    }

    [Test]
    public void Contribute_AddsEveryGuardAsAHookWithItsEventAndMatcher()
    {
        GuardHookContributor contributor = new([
            Guard("guard", "one") with { Event = "PreToolUse", Matcher = "Bash" },
            Guard("guard", "two") with { Name = "second", Event = "Stop", Matcher = null },
        ]);
        LaunchDraft draft = Draft();

        contributor.Contribute(draft);

        Assert.That(draft.Hooks, Is.EqualTo(new[]
        {
            new LaunchHook("PreToolUse", "Bash", "guard one"),
            new LaunchHook("Stop", null, "guard two"),
        }));
    }

    [Test]
    public void Contribute_RefusesEveryLaunchWhenAGuardHasNoUsableCommandLine()
    {
        GuardHookContributor contributor = new([Guard("guard", "ok"), Guard("guard", "100%")]);

        Assert.Multiple(() =>
        {
            Assert.That(contributor.Failure, Does.Contain("'refuse'"));
            Assert.That(() => contributor.Contribute(Draft()), Throws.InvalidOperationException.With.Message.Contain("100%"));
        });
    }

    [Test]
    public void Compose_WritesTheBoardsHookAndThePacksGuardsIntoOneSettingsFile()
    {
        string data = Path.Combine(Path.GetTempPath(), $"theseus-guards-{Guid.NewGuid():N}");

        try
        {
            PackManifest pack = ((PackBinding.Loaded)PackLoader.Load(TestPacks.Folder("launch"))).Manifest;
            TheseusPaths paths = new(data, Path.Combine(data, "claude-home"));
            const string hook = @"C:\Program Files\Theseus\Theseus.Hook.exe";
            LaunchComposer composer = new(paths, hook, new SystemClock());

            LaunchSpec composed = composer.Compose(Draft(), [new GuardHookContributor(pack.Guards)]);
            JsonObject hooks = JsonNode.Parse(File.ReadAllText(composed.SettingsPath!))!["hooks"]!.AsObject();
            string guardCommand = GuardCommandLine.For(pack.Guards.Single());

            Assert.Multiple(() =>
            {
                Assert.That(hooks.Select(pair => pair.Key), Is.SupersetOf(PerLaunchSettings.BoardEvents.Append("PreToolUse")));
                Assert.That((string?)hooks["Stop"]![0]!["hooks"]![0]!["command"], Is.EqualTo(PerLaunchSettings.BoardHookCommand(hook)));
                Assert.That((string?)hooks["PreToolUse"]![0]!["matcher"], Is.EqualTo("Bash"));
                Assert.That((string?)hooks["PreToolUse"]![0]!["hooks"]![0]!["command"], Is.EqualTo(guardCommand));
                Assert.That(guardCommand, Does.Contain("\"" + Path.Combine(pack.Root, "guards", "with space", "Refuse.ps1").Replace('\\', '/') + "\""));
            });
        }
        finally
        {
            if (Directory.Exists(data))
            {
                Directory.Delete(data, recursive: true);
            }
        }
    }

    private static PackGuard Guard(string command, params string[] arguments) =>
        new("refuse", Root, "PreToolUse", "Bash", command, arguments);

    private static LaunchDraft Draft() =>
        new(new LaunchSpec("3f2b1c40-9d5e-4a10-8b77-2c9e1d4a55aa", LaunchMode.FirstRun, @"C:\bin\claude.exe", @"C:\work\repo",
            "card", "Begin.", []), "sample-card", "0123456789abcdef0123456789abcdef");
}
