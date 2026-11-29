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

        Assert.That(writer.Prompt, Does.Contain("Commit each scenario once it is written, if that folder is a git repository; never make it one."));
    }

    [Test]
    public void AWritersPromptTheseusWrote_IsItsOwn_HoweverItsWorkHasChangedSince()
    {
        var made = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus", ["method-kit"]);
        var today = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus", ["method-kit", "pr-ci-status"], ["pr-ci-status"]);
        var older = string.Join(Environment.NewLine, made.Prompt.Split(Environment.NewLine).Where(line => !line.StartsWith("Commit", StringComparison.Ordinal)));

        Assert.That((ScenarioWriterCard.IsTheseusOwn(made.Prompt, today.Prompt), ScenarioWriterCard.IsTheseusOwn(older, today.Prompt)),
            Is.EqualTo((true, true)), "a prompt saved before the commit line was added is Theseus's too");
    }

    [Test]
    public void AWritersPromptTheOwnerEdited_IsNotTheseusOwn_SoItIsKept()
    {
        var today = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus", ["pr-ci-status"], ["pr-ci-status"]);

        Assert.That(ScenarioWriterCard.IsTheseusOwn(today.Prompt + Environment.NewLine + "Write them in Welsh.", today.Prompt), Is.False,
            "rubric R17: an edit is never lost without a word");
    }

    [Test]
    public void AWriterWithNothingNeeded_HasNoLineForIt()
    {
        var writer = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus", ["pr-ci-status"], []);

        Assert.That(writer.Prompt, Does.Not.Contain("This run is for"));
    }
}
