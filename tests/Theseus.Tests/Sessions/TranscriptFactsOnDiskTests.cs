using Theseus.App.Services;

namespace Theseus.Tests.Sessions;

[TestFixture]
public class TranscriptFactsOnDiskTests
{
    private const string SessionId = "6a3e9b20-1c4d-4f8e-8b7a-5d2c1e0f9a34";

    private string _directory = string.Empty;
    private string _projects = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-transcript-facts-{Guid.NewGuid():N}");
        _projects = Path.Combine(_directory, "projects");
        Directory.CreateDirectory(Path.Combine(_projects, "C--work-sample"));
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public async Task Refresh_MeasuresTheTranscriptUnderTheGivenProjectsFolder()
    {
        string transcript = Path.Combine(_projects, "C--work-sample", $"{SessionId}.jsonl");
        File.WriteAllText(transcript, "{\"type\":\"user\"}\n{\"type\":\"user\"}\n");
        TranscriptFacts facts = new(_projects);

        facts.Refresh([(SessionId, false)]);
        await facts.SettleAsync();

        Assert.That(facts.Known(SessionId).Measured.TotalBytes, Is.EqualTo(new FileInfo(transcript).Length));
    }

    [Test]
    public async Task Refresh_FindsNothingWhenTheTranscriptIsOutsideTheGivenProjectsFolder()
    {
        string elsewhere = Path.Combine(_directory, "elsewhere", "C--work-sample");
        Directory.CreateDirectory(elsewhere);
        File.WriteAllText(Path.Combine(elsewhere, $"{SessionId}.jsonl"), "{\"type\":\"user\"}\n");
        TranscriptFacts facts = new(_projects);

        facts.Refresh([(SessionId, false)]);
        await facts.SettleAsync();

        Assert.That(facts.Known(SessionId).Measured.TotalBytes, Is.Zero);
    }
}
