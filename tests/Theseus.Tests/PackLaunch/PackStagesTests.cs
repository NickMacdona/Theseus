using Theseus.Core.Launching;
using Theseus.Core.Pack;
using Theseus.Core.Terminal;
using Theseus.Tests.Pack;

namespace Theseus.Tests.PackLaunch;

[TestFixture]
public class PackStagesTests
{
    private PackManifest _pack = null!;

    [SetUp]
    public void SetUp() => _pack = ((PackBinding.Loaded)PackLoader.Load(TestPacks.Folder("launch"))).Manifest;

    [Test]
    public void StageFor_MatchesALaneLooselyAndResolvesPathFactsAgainstThePackRoot()
    {
        StageFacts? stage = new PackStages(new PackBinding.Loaded(_pack)).StageFor("walk");

        Assert.Multiple(() =>
        {
            Assert.That(stage?.Name, Is.EqualTo("Walk"));
            Assert.That(stage?.HoldsLocks, Is.EqualTo(new[] { "shared-stack" }));
            Assert.That(stage?.Facts, Is.EqualTo(new[]
            {
                new KeyValuePair<string, string>("entry", Path.Combine(_pack.Root, "stages", "walk.md")),
                new KeyValuePair<string, string>("kind", "manual"),
            }));
        });
    }

    [Test]
    public void StageFor_IsNullForALaneThatIsNoStage()
    {
        Assert.That(new PackStages(new PackBinding.Loaded(_pack)).StageFor("Doing"), Is.Null);
    }

    [Test]
    public void StageFor_IsNullForEveryLaneWithNoPack()
    {
        PackStages stages = new(PackBinding.None.Instance);

        Assert.Multiple(() =>
        {
            Assert.That(stages.All, Is.Empty);
            Assert.That(stages.StageFor("Walk"), Is.Null);
        });
    }

    [Test]
    public void Unmatched_ListsTheStagesNoLaneMatches()
    {
        Assert.That(new PackStages(new PackBinding.Loaded(_pack)).Unmatched(["Doing", "W-A-L-K"]), Is.EqualTo(new[] { "Nowhere" }));
    }

    [Test]
    public void Line_NamesTheStageAndEachFact()
    {
        StageFacts stage = new("Walk", [], [new("entry", @"C:\pack\stages\walk.md"), new("kind", "manual")]);

        Assert.That(stage.Line, Is.EqualTo(@"Stage: Walk. entry: C:\pack\stages\walk.md. kind: manual."));
    }

    [TestCase("https://example.invalid/stage", "https://example.invalid/stage")]
    [TestCase("manual", "manual")]
    public void ResolveFact_LeavesALinkOrAPlainWordAlone(string value, string expected)
    {
        Assert.That(PackStages.ResolveFact(_pack.Root, value), Is.EqualTo(expected));
    }

    [Test]
    public void ResolveFact_ResolvesANameThatExistsAtTheRoot()
    {
        Assert.That(PackStages.ResolveFact(_pack.Root, "stages"), Is.EqualTo(Path.Combine(_pack.Root, "stages")));
    }

    [Test]
    public void Contribute_AddsTheStageLineToTheOpeningOfALaunchOnACardInAStage()
    {
        PackStages stages = new(new PackBinding.Loaded(_pack));
        LaunchDraft inStage = Draft("walk-card");
        LaunchDraft elsewhere = Draft("other-card");
        StageOpeningContributor contributor = new(stages, card => card == "walk-card" ? "Walk" : "Doing");

        contributor.Contribute(inStage);
        contributor.Contribute(elsewhere);

        Assert.Multiple(() =>
        {
            Assert.That(inStage.OpeningFacts, Is.EqualTo(new[] { stages.StageFor("Walk")!.Line }));
            Assert.That(elsewhere.OpeningFacts, Is.Empty);
        });
    }

    [Test]
    public void Build_PutsExtraArgumentsStraightAfterTheIdentityAndAheadOfEveryVariadicFlag()
    {
        LaunchSpec spec = Draft("card").Spec with
        {
            ExtraArguments = ["-p", "--model", "small"],
            AddDirectories = [@"C:\more"],
            McpConfig = "{}",
        };

        IReadOnlyList<string> argv = ClaudeArgumentBuilder.Build(spec);

        Assert.Multiple(() =>
        {
            Assert.That(argv.Take(5), Is.EqualTo(new[] { "--session-id", spec.SessionId, "-p", "--model", "small" }));
            Assert.That(argv.Skip(5), Does.Not.Contain("-p"));
        });
    }

    [Test]
    public void Build_PassesNoExtraArgumentsByDefault()
    {
        IReadOnlyList<string> argv = ClaudeArgumentBuilder.Build(Draft("card").Spec);

        Assert.That(argv[2], Is.EqualTo("-n"));
    }

    private static LaunchDraft Draft(string card) =>
        new(new LaunchSpec("3f2b1c40-9d5e-4a10-8b77-2c9e1d4a55aa", LaunchMode.FirstRun, @"C:\bin\claude.exe", @"C:\work\repo",
            "card", "Begin.", []), card, "0123456789abcdef0123456789abcdef");
}
