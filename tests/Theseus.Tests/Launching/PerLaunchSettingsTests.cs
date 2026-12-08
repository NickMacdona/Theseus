using System.Text.Json;
using Theseus.Core.Launching;

namespace Theseus.Tests.Launching;

[TestFixture]
public class PerLaunchSettingsTests
{
    private const string HookPath = @"C:\Program Files\Theseus\Theseus.Hook.exe";

    [Test]
    public void Json_HoldsNothingButAHooksBlock()
    {
        using JsonDocument settings = JsonDocument.Parse(PerLaunchSettings.Json(HookPath, []));

        Assert.That(settings.RootElement.EnumerateObject().Select(property => property.Name), Is.EqualTo(new[] { "hooks" }));
    }

    [Test]
    public void Json_RegistersTheBoardsHookInDeliverModeOnItsFourEvents()
    {
        using JsonDocument settings = JsonDocument.Parse(PerLaunchSettings.Json(HookPath, []));
        JsonElement hooks = settings.RootElement.GetProperty("hooks");

        Assert.That(hooks.EnumerateObject().Select(property => property.Name),
            Is.EquivalentTo(new[] { "UserPromptSubmit", "PostToolUse", "Stop", "SessionStart" }));

        foreach (JsonProperty registered in hooks.EnumerateObject())
        {
            JsonElement registration = registered.Value.EnumerateArray().Single();
            JsonElement command = registration.GetProperty("hooks").EnumerateArray().Single();

            Assert.Multiple(() =>
            {
                Assert.That(registration.TryGetProperty("matcher", out _), Is.False);
                Assert.That(command.GetProperty("type").GetString(), Is.EqualTo("command"));
                Assert.That(command.GetProperty("command").GetString(),
                    Is.EqualTo("\"C:\\Program Files\\Theseus\\Theseus.Hook.exe\" deliver"),
                    "an unquoted path with a space in it is two words to the shell that runs it");
            });
        }
    }

    [Test]
    public void Json_AddsContributedHooksBesideTheBoardsOwn()
    {
        string json = PerLaunchSettings.Json(HookPath,
        [
            new LaunchHook("PreToolUse", "Bash", "guard.exe --check"),
            new LaunchHook("Stop", null, "after-stop.exe"),
        ]);

        using JsonDocument settings = JsonDocument.Parse(json);
        JsonElement hooks = settings.RootElement.GetProperty("hooks");
        JsonElement guard = hooks.GetProperty("PreToolUse").EnumerateArray().Single();

        Assert.Multiple(() =>
        {
            Assert.That(guard.GetProperty("matcher").GetString(), Is.EqualTo("Bash"));
            Assert.That(guard.GetProperty("hooks")[0].GetProperty("command").GetString(), Is.EqualTo("guard.exe --check"));
            Assert.That(hooks.GetProperty("Stop").GetArrayLength(), Is.EqualTo(2));
            Assert.That(hooks.GetProperty("Stop")[1].GetProperty("hooks")[0].GetProperty("command").GetString(),
                Is.EqualTo("after-stop.exe"));
        });
    }

    [TestCase("", "guard.exe")]
    [TestCase("PreToolUse", " ")]
    public void Json_RefusesAHookWithNoEventOrNoCommand(string hookEvent, string command)
    {
        Assert.That(() => PerLaunchSettings.Json(HookPath, [new LaunchHook(hookEvent, null, command)]),
            Throws.InvalidOperationException);
    }

    [Test]
    public void Write_RefusesALaunchIdThatCouldLeaveTheFolder()
    {
        LaunchSpec spec = new("3f2b1c40-9d5e-4a10-8b77-2c9e1d4a55aa", LaunchMode.FirstRun, @"C:\claude.exe", @"C:\work\repo",
            "Contact form validation", "Carry on.", []);
        PerLaunchSettings settings = new(Path.Combine(Path.GetTempPath(), $"theseus-settings-{Guid.NewGuid():N}"), HookPath);

        Assert.That(() => settings.Write(new LaunchDraft(spec, "contact-forms", @"..\elsewhere")),
            Throws.InvalidOperationException);
    }
}
