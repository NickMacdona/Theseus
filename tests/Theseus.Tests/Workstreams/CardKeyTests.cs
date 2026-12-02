using System.Text.Json;
using Theseus.Model.Workstreams;

namespace Theseus.Tests.Workstreams;

public sealed class CardKeyTests
{
    private const string Stored = "the-layers-exist";

    [Test]
    public void AValue_IsWrittenAsThePlainStringFilesHeld_AndReadsBackEqual()
    {
        CardKey value = new(Stored);

        string json = JsonSerializer.Serialize(value);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("\"" + Stored + "\""));
            Assert.That(JsonSerializer.Deserialize<CardKey>(json), Is.EqualTo(value));
        });
    }

    [Test]
    public void AsADictionaryKey_ItIsWrittenAsThePlainString_AndReadsBackEqual()
    {
        Dictionary<CardKey, int> map = new() { [new CardKey(Stored)] = 1 };

        string json = JsonSerializer.Serialize(map);
        Dictionary<CardKey, int>? read = JsonSerializer.Deserialize<Dictionary<CardKey, int>>(json);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("{\"" + Stored + "\":1}"));
            Assert.That(read![new CardKey(Stored)], Is.EqualTo(1));
        });
    }

    [Test]
    public void TodaysOtherSpelling_IsTheSameValue()
    {
        CardKey stored = new(Stored);
        CardKey other = new("The-Layers-Exist");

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
        Assert.That(() => JsonSerializer.Deserialize<CardKey>("\"   \""), Throws.InstanceOf<JsonException>());
    }
}
