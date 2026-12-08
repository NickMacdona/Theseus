using Theseus.App.Services;

namespace Theseus.Tests.Launching;

[TestFixture]
public class TranscriptExistsTests
{
    private const string SessionId = "0f7c2a1e-5d1b-4c39-9a51-2b0d3e6f7a80";

    private string _directory = string.Empty;
    private string _projects = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-transcript-exists-{Guid.NewGuid():N}");
        _projects = Path.Combine(_directory, "projects");
        Directory.CreateDirectory(Path.Combine(_projects, "C--work-sample"));
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void TranscriptExists_FindsATranscriptInAnyProjectUnderTheGivenFolder()
    {
        File.WriteAllText(Path.Combine(_projects, "C--work-sample", $"{SessionId}.jsonl"), "{}\n");

        Assert.That(LaunchCoordinator.TranscriptExists(_projects, SessionId), Is.True);
    }

    [Test]
    public void TranscriptExists_IsFalseWhenTheGivenFolderHasNoSuchTranscript()
    {
        Assert.That(LaunchCoordinator.TranscriptExists(_projects, SessionId), Is.False);
    }

    [Test]
    public void TranscriptExists_IsFalseWhenTheGivenFolderDoesNotExist()
    {
        Assert.That(LaunchCoordinator.TranscriptExists(Path.Combine(_directory, "missing"), SessionId), Is.False);
    }
}
