using System.Text.Json;
using Theseus.Model.Locks;

namespace Theseus.Tests.Locks;

public sealed class LockTokenTests
{
    private const string Stored = "4b1d0c9e2f7a";

    [Test]
    public void AValue_IsWrittenAsThePlainStringFilesHeld_AndReadsBackEqual()
    {
        LockToken value = new(Stored);

        string json = JsonSerializer.Serialize(value);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("\"" + Stored + "\""));
            Assert.That(JsonSerializer.Deserialize<LockToken>(json), Is.EqualTo(value));
        });
    }

    [Test]
    public void AsADictionaryKey_ItIsWrittenAsThePlainString_AndReadsBackEqual()
    {
        Dictionary<LockToken, int> map = new() { [new LockToken(Stored)] = 1 };

        string json = JsonSerializer.Serialize(map);
        Dictionary<LockToken, int>? read = JsonSerializer.Deserialize<Dictionary<LockToken, int>>(json);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("{\"" + Stored + "\":1}"));
            Assert.That(read![new LockToken(Stored)], Is.EqualTo(1));
        });
    }

    [Test]
    public void TheSameTextInAnotherCase_IsADifferentToken()
    {
        LockToken stored = new(Stored);
        LockToken other = new("4B1D0C9E2F7A");

        Assert.Multiple(() =>
        {
            Assert.That(stored == other, Is.False);
            Assert.That(stored.Equals(other), Is.False);
        });
    }

    [Test]
    public void TextThatIsNotOne_FailsAsAnUnreadableFile()
    {
        Assert.That(() => JsonSerializer.Deserialize<LockToken>("\" \""), Throws.InstanceOf<JsonException>());
    }
}
