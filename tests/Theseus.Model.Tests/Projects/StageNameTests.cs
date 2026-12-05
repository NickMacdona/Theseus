using System.Text.Json;
using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

public sealed class StageNameTests
{
    private const string Stored = "Build";

    [Test]
    public void AValue_IsWrittenAsThePlainStringFilesHeld_AndReadsBackEqual()
    {
        StageName value = new(Stored);

        string json = JsonSerializer.Serialize(value);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("\"" + Stored + "\""));
            Assert.That(JsonSerializer.Deserialize<StageName>(json), Is.EqualTo(value));
        });
    }

    [Test]
    public void AsADictionaryKey_ItIsWrittenAsThePlainString_AndReadsBackEqual()
    {
        Dictionary<StageName, int> map = new() { [new StageName(Stored)] = 1 };

        string json = JsonSerializer.Serialize(map);
        Dictionary<StageName, int>? read = JsonSerializer.Deserialize<Dictionary<StageName, int>>(json);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("{\"" + Stored + "\":1}"));
            Assert.That(read![new StageName(Stored)], Is.EqualTo(1));
        });
    }

    [Test]
    public void TodaysOtherSpelling_IsTheSameValue()
    {
        StageName stored = new(Stored);
        StageName other = new("build");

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
        Assert.That(() => JsonSerializer.Deserialize<StageName>("\"\""), Throws.InstanceOf<JsonException>());
    }
}
