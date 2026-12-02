using System.Text.Json;
using Theseus.Model.Runs;

namespace Theseus.Tests.Runs;

public sealed class RunIdTests
{
    private const string Stored = "3f2c6a1e-8b4d-4c2a-9e7f-0a1b2c3d4e5f";

    [Test]
    public void AValue_IsWrittenAsThePlainStringFilesHeld_AndReadsBackEqual()
    {
        RunId value = new(Stored);

        string json = JsonSerializer.Serialize(value);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("\"" + Stored + "\""));
            Assert.That(JsonSerializer.Deserialize<RunId>(json), Is.EqualTo(value));
        });
    }

    [Test]
    public void AsADictionaryKey_ItIsWrittenAsThePlainString_AndReadsBackEqual()
    {
        Dictionary<RunId, int> map = new() { [new RunId(Stored)] = 1 };

        string json = JsonSerializer.Serialize(map);
        Dictionary<RunId, int>? read = JsonSerializer.Deserialize<Dictionary<RunId, int>>(json);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("{\"" + Stored + "\":1}"));
            Assert.That(read![new RunId(Stored)], Is.EqualTo(1));
        });
    }

    [Test]
    public void TodaysOtherSpelling_IsTheSameValue()
    {
        RunId stored = new(Stored);
        RunId other = new("3F2C6A1E-8B4D-4C2A-9E7F-0A1B2C3D4E5F");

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
        Assert.That(() => JsonSerializer.Deserialize<RunId>("\"not-a-guid\""), Throws.InstanceOf<JsonException>());
    }
}
