using Theseus.Core.Abstractions;

namespace Theseus.Tests;

/// <summary>
/// Points the whole test process at folders that do not exist, then checks nothing made them.
/// Anything that ran the application's real startup, or built its paths from the environment and
/// wrote to them, would create the data folder; no test has a reason to.
/// </summary>
[SetUpFixture]
public class TestProcess
{
    public static string Root { get; } = Path.Combine(Path.GetTempPath(), $"theseus-must-stay-absent-{Guid.NewGuid():N}");

    public static string DataDirectory => Path.Combine(Root, "data");

    public static string ClaudeHome => Path.Combine(Root, "claude");

    [OneTimeSetUp]
    public void PointTheProcessAwayFromTheRealFolders()
    {
        Environment.SetEnvironmentVariable(TheseusPaths.DataVariable, DataDirectory);
        Environment.SetEnvironmentVariable(TheseusPaths.ClaudeHomeVariable, ClaudeHome);
    }

    [OneTimeTearDown]
    public void NothingWasWrittenWhereTheApplicationWouldWrite()
    {
        Assert.That(Directory.Exists(Root), Is.False,
            $"a test created {Root}: something ran the application's startup or wrote through the environment's paths");
    }
}
