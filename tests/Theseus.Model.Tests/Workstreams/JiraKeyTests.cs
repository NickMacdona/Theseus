using System.Text.Json;
using Theseus.Model.Workstreams;

namespace Theseus.Tests.Workstreams;

public sealed class JiraKeyTests
{
    private const string Stored = "ABC-123";

    [Test]
    public void AValue_IsWrittenAsThePlainStringFilesHeld_AndReadsBackEqual()
    {
        JiraKey value = new(Stored);

        string json = JsonSerializer.Serialize(value);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("\"" + Stored + "\""));
            Assert.That(JsonSerializer.Deserialize<JiraKey>(json), Is.EqualTo(value));
        });
    }

    [Test]
    public void AsADictionaryKey_ItIsWrittenAsThePlainString_AndReadsBackEqual()
    {
        Dictionary<JiraKey, int> map = new() { [new JiraKey(Stored)] = 1 };

        string json = JsonSerializer.Serialize(map);
        Dictionary<JiraKey, int>? read = JsonSerializer.Deserialize<Dictionary<JiraKey, int>>(json);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("{\"" + Stored + "\":1}"));
            Assert.That(read![new JiraKey(Stored)], Is.EqualTo(1));
        });
    }

    [Test]
    public void TodaysOtherSpelling_IsTheSameValue()
    {
        JiraKey stored = new(Stored);
        JiraKey other = new("abc-123");

        Assert.Multiple(() =>
        {
            Assert.That(stored == other, Is.True);
            Assert.That(stored.Equals(other), Is.True);
            Assert.That(stored.GetHashCode(), Is.EqualTo(other.GetHashCode()));
        });
    }

    [Test]
    public void TextThatIsNotOne_FailsAsAnUnreadableFile()
    {
        Assert.That(() => JsonSerializer.Deserialize<JiraKey>("\"ABC123\""), Throws.InstanceOf<JsonException>());
    }
}
