using Theseus.Model.Method;

namespace Theseus.Tests.Method;

/// <summary>What Theseus checks for itself, and where a pipeline file says otherwise.</summary>
[TestFixture]
public class TheseusEnforcementTests
{
    private static MethodPipeline Pipeline(string name, params (string Id, string Gate)[] stages) => new(name, string.Empty, null,
        [.. stages.Select(stage => new PipelineStageText(stage.Id, null, null, null, [], new StageGate(stage.Gate, null, null), null, null,
            new MethodSource($"method/pipelines/{name}.yaml")))], new MethodSource($"method/pipelines/{name}.yaml"));

    [Test]
    public void ThisRepositorysPipelines_AgreeWithWhatTheseusRuns()
    {
        TheseusEnforcement enforcement = new TheseusEnforcement();

        Assert.That(MethodFixtures.Repo().Pipelines.SelectMany(enforcement.Disagreements), Is.Empty);
    }

    [Test]
    public void AStageTheseusDoesNotKnow_IsSaidInWords()
    {
        MethodPipeline feature = Pipeline("feature", ("research", "none"), ("design", "none"), ("spec", "human"), ("plan", "evidence"),
            ("implement", "none"), ("verify", "evidence"), ("review", "evidence"), ("compound", "none"));

        Assert.That(new TheseusEnforcement().Disagreements(feature),
            Is.EqualTo(new[] { "feature.yaml names a stage 'design' that Theseus does not know: Theseus will not show it on the board." }));
    }

    [Test]
    public void AStageMissingFromTheFile_AndASpecWithNoOwnersGate_AreSaidInWords()
    {
        MethodPipeline bug = Pipeline("bug", ("reproduce", "evidence"), ("rule", "evidence"), ("fix", "none"), ("verify", "evidence"),
            ("review", "evidence"));

        Assert.That(new TheseusEnforcement().Disagreements(bug), Is.EqualTo(new[]
        {
            "Theseus holds work at the owner's gate after 'rule'; bug.yaml gives it: Passes on its record.",
            "Theseus shows a compound stage for a bug that bug.yaml does not have.",
        }));
    }

    [Test]
    public void APipelineTheseusDoesNotRun_IsSaidInWords()
    {
        Assert.That(new TheseusEnforcement().Disagreements(Pipeline("spike", ("work", "none"))).Single(),
            Does.StartWith("Theseus does not run a pipeline called 'spike'"));
    }

    [Test]
    public void TheseusEnforces_TheSpecAndVerifyGates_AndNoOther()
    {
        MethodPipeline feature = MethodFixtures.Repo().Pipelines.Single(pipeline => pipeline.Name == "feature");
        TheseusEnforcement enforcement = new TheseusEnforcement();

        Assert.That(feature.Stages.Where(stage => enforcement.Enforces(feature, stage)).Select(stage => stage.Id),
            Is.EqualTo(new[] { "spec", "verify" }));
    }

    [Test]
    public void TheFacts_NameEveryGuardTheseusInstalls()
    {
        Assert.That(new TheseusEnforcement().Facts().Select(fact => fact.Title),
            Is.SupersetOf(new[] { "Holdout guard", "Trunk guard", "Tests-lock guard", "The spec gate", "The verify gate" }));
    }
}
