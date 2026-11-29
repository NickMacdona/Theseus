using Theseus.Core.Links;

namespace Theseus.Tests.Links;

/// <summary>
/// The writer Theseus starts is told which built work needs a test case, and to commit what it writes: told neither, the
/// Theseus project's writer found test cases already there and stopped with nothing written, so no check could start
/// (checks-run-by-themselves, 2026-11-28).
/// </summary>
[TestFixture]
public class ScenarioWriterPromptTests
{
    [Test]
    public void AWriterStartedForBuiltWork_IsToldWhichWorkNoScenarioNamesYet()
    {
        var writer = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus", ["pr-ci-status", "card-branches"],
            ["pr-ci-status"]);

        Assert.That(writer.Prompt, Does.Contain("This run is for built work that no scenario names yet: pr-ci-status."));
    }

    [Test]
    public void AWriter_IsToldToCommitWhatItWrites_SoItsRunCountsAsProgress()
    {
        var writer = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus");

        Assert.That(writer.Prompt, Does.Contain("Commit each scenario to that folder's git repository once it is written."));
    }

    [Test]
    public void AWriterWithNothingNeeded_HasNoLineForIt()
    {
        var writer = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus", ["pr-ci-status"], []);

        Assert.That(writer.Prompt, Does.Not.Contain("This run is for"));
    }
}
