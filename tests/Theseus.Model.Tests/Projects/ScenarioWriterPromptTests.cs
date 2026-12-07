using Theseus.Model.Projects;

namespace Theseus.Tests.Projects;

/// <summary>
/// The writer Theseus starts is told which built work needs a test case, and to commit what it writes: told neither, the
/// Theseus project's writer found test cases already there and stopped with nothing written, so no check could start
/// .
/// </summary>
[TestFixture]
public class ScenarioWriterPromptTests
{
    [Test]
    public void AWriterStartedForBuiltWork_IsToldWhichWorkNoScenarioNamesYet()
    {
        ScenarioWriterCard writer = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus", ["pr-ci-status", "card-branches"],
            ["pr-ci-status"]);

        Assert.That(writer.Prompt, Does.Contain("This run is for built work that no scenario names yet: pr-ci-status."));
    }

    [Test]
    public void AWriter_IsToldToCommitWhatItWrites_SoItsRunCountsAsProgress()
    {
        ScenarioWriterCard writer = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus");

        Assert.That(writer.Prompt, Does.Contain("Commit each scenario once it is written, if that folder is a git repository; never make it one."));
    }

    [Test]
    public void AWritersPromptTheseusWrote_IsItsOwn_HoweverItsWorkHasChangedSince()
    {
        ScenarioWriterCard made = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus", ["method-kit"]);
        ScenarioWriterCard today = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus", ["method-kit", "pr-ci-status"], ["pr-ci-status"]);
        string older = string.Join(Environment.NewLine, made.Prompt.Split(Environment.NewLine).Where(line => !line.StartsWith("Commit", StringComparison.Ordinal)));

        Assert.That((ScenarioWriterCard.IsTheseusOwn(made.Prompt, today.Prompt), ScenarioWriterCard.IsTheseusOwn(older, today.Prompt)),
            Is.EqualTo((true, true)), "a prompt saved before the commit line was added is Theseus's too");
    }

    [Test]
    public void AWritersPromptFromBeforeChecksLines_IsTheseusOwn()
    {
        ScenarioWriterCard today = ScenarioWriterCard.For("BuildYourMarket MCP server", @"<root>\bym", @"<projects>\bym", ["bym-mcp-identity"], ["bym-mcp-identity"]);
        string made = string.Join(Environment.NewLine,
        [
            @"You write the holdout scenarios for BuildYourMarket MCP server, in <root>\bym.",
            @"Read the project's project.md and the specs under <projects>\bym\work.",
            "Write each scenario as a file there: what is set up, what is done, and what must be true afterwards, in words a verifier can check against the running work.",
            @"Keep the results folder for verifiers' reports. Change nothing outside <root>\bym: you write scenarios, never code.",
            "When they are written, say so and stop.",
        ]);

        Assert.That(ScenarioWriterCard.IsTheseusOwn(made, today.Prompt), Is.True,
            "seen live on 2026-11-29: that writer, made on 2026-11-22, was kept as if edited and never told its work");
    }

    [Test]
    public void AWritersPromptTheOwnerEdited_IsNotTheseusOwn_SoItIsKept()
    {
        ScenarioWriterCard today = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus", ["pr-ci-status"], ["pr-ci-status"]);

        Assert.That(ScenarioWriterCard.IsTheseusOwn(today.Prompt + Environment.NewLine + "Write them in Welsh.", today.Prompt), Is.False,
            "rubric R17: an edit is never lost without a word");
    }

    [Test]
    public void AWriterWithNothingNeeded_HasNoLineForIt()
    {
        ScenarioWriterCard writer = ScenarioWriterCard.For("Theseus", @"<root>\tests", @"<projects>\theseus", ["pr-ci-status"], []);

        Assert.That(writer.Prompt, Does.Not.Contain("This run is for"));
    }
}
