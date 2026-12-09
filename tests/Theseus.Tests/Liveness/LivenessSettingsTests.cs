using Theseus.Core.Features;
using Theseus.Core.Liveness;

namespace Theseus.Tests.Liveness;

[TestFixture]
public class LivenessSettingsTests
{
    private string _folder = null!;

    [SetUp]
    public void SetUp() => _folder = Lines.TempFolder("settings");

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [Test]
    public void Read_WithNoFileGivesTheDefaults()
    {
        LivenessSettings settings = new FeatureSettings(_folder).Read<LivenessSettings>(LivenessSettings.Feature).Validated("liveness.json");

        Assert.That(
            (settings.QuietBetweenToolCalls, settings.QuietDuringToolCall, settings.GoneAfter, settings.SubAgentRetention,
                settings.GapTickInterval, settings.GapTolerance),
            Is.EqualTo((TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromHours(1), TimeSpan.FromHours(1),
                TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(60))));
    }

    [Test]
    public void Read_TakesDurationsWrittenAsHoursMinutesAndSeconds()
    {
        File.WriteAllText(Path.Combine(_folder, "liveness.json"), """{ "quietBetweenToolCalls": "00:00:02", "goneAfter": "02:00:00" }""");

        LivenessSettings settings = new FeatureSettings(_folder).Read<LivenessSettings>(LivenessSettings.Feature);

        Assert.That((settings.QuietBetweenToolCalls, settings.GoneAfter), Is.EqualTo((TimeSpan.FromSeconds(2), TimeSpan.FromHours(2))));
    }

    [TestCase(nameof(LivenessSettings.QuietBetweenToolCalls), "00:00:00")]
    [TestCase(nameof(LivenessSettings.QuietDuringToolCall), "-00:05:00")]
    [TestCase(nameof(LivenessSettings.SubAgentRetention), "00:00:00")]
    [TestCase(nameof(LivenessSettings.GapTickInterval), "00:00:00")]
    [TestCase(nameof(LivenessSettings.GapTolerance), "-00:00:01")]
    [TestCase(nameof(LivenessSettings.GoneAfter), "00:20:00")]
    [TestCase(nameof(LivenessSettings.GoneAfter), "00:30:00")]
    public void Validated_RefusesAnInvalidValueNamingTheProperty(string property, string value)
    {
        string json = $$"""{ "{{char.ToLowerInvariant(property[0]) + property[1..]}}": "{{value}}" }""";
        File.WriteAllText(Path.Combine(_folder, "liveness.json"), json);
        FeatureSettings store = new(_folder);

        FeatureSettingsException thrown = Assert.Throws<FeatureSettingsException>(
            () => store.Read<LivenessSettings>(LivenessSettings.Feature).Validated(store.PathFor(LivenessSettings.Feature)))!;

        Assert.That(thrown.Message, Does.Contain(property).And.Contain(store.PathFor(LivenessSettings.Feature)));
    }
}
