using System.Text.Json;
using Theseus.Model.Sessions;

namespace Theseus.Tests.Sessions;

public sealed class SessionIdTests
{
    private const string Stored = "3f2c6a1e-8b4d-4c2a-9e7f-0a1b2c3d4e5f";

    [Test]
    public void AValue_IsWrittenAsThePlainStringFilesHeld_AndReadsBackEqual()
    {
        SessionId value = new(Stored);

        string json = JsonSerializer.Serialize(value);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("\"" + Stored + "\""));
            Assert.That(JsonSerializer.Deserialize<SessionId>(json), Is.EqualTo(value));
        });
    }

    [Test]
    public void AsADictionaryKey_ItIsWrittenAsThePlainString_AndReadsBackEqual()
    {
        Dictionary<SessionId, int> map = new() { [new SessionId(Stored)] = 1 };

        string json = JsonSerializer.Serialize(map);
        Dictionary<SessionId, int>? read = JsonSerializer.Deserialize<Dictionary<SessionId, int>>(json);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("{\"" + Stored + "\":1}"));
            Assert.That(read![new SessionId(Stored)], Is.EqualTo(1));
        });
    }

    [Test]
    public void TodaysOtherSpelling_IsTheSameValue()
    {
        SessionId stored = new(Stored);
        SessionId other = new("3F2C6A1E-8B4D-4C2A-9E7F-0A1B2C3D4E5F");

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
        Assert.That(() => JsonSerializer.Deserialize<SessionId>("\"\""), Throws.InstanceOf<JsonException>());
    }
}
