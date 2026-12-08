using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>A snapshot of the records a session's prose rests on says what has moved since, in plain words.</summary>
[TestFixture]
public class OverviewSnapshotTests
{
    private static OverviewSnapshot Snapshot(IReadOnlyDictionary<string, string> objectives, params string[] decisions) =>
        new(objectives, decisions, ["repo | code"]);

    [Test]
    public void NothingMoved_SaysNothing()
    {
        OverviewSnapshot then = Snapshot(new Dictionary<string, string> { ["1.1"] = "Next" }, "a");

        Assert.That(then.MovedSince(then), Is.Empty);
    }

    [Test]
    public void StatesAndDecisionsThatMoved_AreCountedInOnePhrase()
    {
        OverviewSnapshot then = Snapshot(new Dictionary<string, string> { ["1.1"] = "Next", ["1.2"] = "Next" }, "a");
        OverviewSnapshot now = Snapshot(new Dictionary<string, string> { ["1.1"] = "Done", ["1.2"] = "Done", ["1.3"] = "Next" }, "a", "b", "c");

        Assert.That(then.MovedSince(now), Is.EqualTo("3 objectives changed state and 2 decisions were added"));
    }

    [Test]
    public void ASnapshot_ReadsBackFromItsJson()
    {
        OverviewSnapshot then = Snapshot(new Dictionary<string, string> { ["1.1"] = "Next" }, "a");
        OverviewNotes notes = new($"Written: 2026-12-01\n\n## Snapshot\n\n```json\n{then.ToJson()}\n```\n");

        Assert.That(notes.Snapshot!.MovedSince(then), Is.Empty);
        Assert.That(notes.Written, Is.EqualTo(new DateOnly(2026, 12, 1)));
    }
}
