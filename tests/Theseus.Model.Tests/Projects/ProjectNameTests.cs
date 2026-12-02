using System.Text.Json;
using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

public sealed class ProjectNameTests
{
    private const string Stored = "Theseus";

    [Test]
    public void AValue_IsWrittenAsThePlainStringFilesHeld_AndReadsBackEqual()
    {
        ProjectName value = new(Stored);

        string json = JsonSerializer.Serialize(value);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("\"" + Stored + "\""));
            Assert.That(JsonSerializer.Deserialize<ProjectName>(json), Is.EqualTo(value));
        });
    }

    [Test]
    public void AsADictionaryKey_ItIsWrittenAsThePlainString_AndReadsBackEqual()
    {
        Dictionary<ProjectName, int> map = new() { [new ProjectName(Stored)] = 1 };

        string json = JsonSerializer.Serialize(map);
        Dictionary<ProjectName, int>? read = JsonSerializer.Deserialize<Dictionary<ProjectName, int>>(json);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("{\"" + Stored + "\":1}"));
            Assert.That(read![new ProjectName(Stored)], Is.EqualTo(1));
        });
    }

    [Test]
    public void TodaysOtherSpelling_IsTheSameValue()
    {
        ProjectName stored = new(Stored);
        ProjectName other = new("theseus");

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
        Assert.That(() => JsonSerializer.Deserialize<ProjectName>("\"  \""), Throws.InstanceOf<JsonException>());
    }
}
