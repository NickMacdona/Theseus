using System.Text.Json.Nodes;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Features;
using Theseus.Core.Launching;
using Theseus.Core.Lineage;
using Theseus.Core.Mcp;
using Theseus.Core.Notes;
using Theseus.Core.Persistence;
using Theseus.Core.Sessions;

namespace Theseus.Tests.Lineage;

/// <summary>The tree, the texts, the settings, the tool, the launch contributor and the run log's fork field.</summary>
[TestFixture]
public class LineageFactsTests
{
    private static readonly DateTimeOffset Forked = new(2030, 1, 2, 8, 0, 0, TimeSpan.Zero);

    private LineageBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new LineageBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Build_ListsEachParentWithItsForksAndKeepsACardThatHasGone()
    {
        const string forkSession = "a1a1a1a1-1111-4222-8333-444455556666";

        await _bed.ForkAsync("root", "Root card", "fork-a", "Fork A", Forked, parentTurnsAtFork: 4);
        await _bed.ForkAsync("root", "Root card", "fork-gone", "Fork that was deleted", Forked.AddMinutes(1));
        await _bed.ForkAsync("fork-a", "Fork A", "grandchild", "Grandchild", Forked.AddMinutes(2));
        await _bed.ForkAsync("archived-parent", "Archived parent", "orphan", "Orphan", Forked);
        _bed.Book.SetGauge(new SessionGauge(LineageBed.ParentSession, 10, 120_000, null, 1));
        _bed.Book.SetGauge(new SessionGauge(forkSession, 6, 50_000, null, 1));

        IReadOnlyList<LineageNode> nodes = LineageTree.Build(
            [
                LineageBed.Card("root", "Root card", LineageBed.ParentSession),
                LineageBed.Card("fork-a", "Fork A", forkSession),
                LineageBed.Card("grandchild", "Grandchild"),
                LineageBed.Card("orphan", "Orphan"),
                LineageBed.Card("archived-parent", "Archived parent", archived: true),
                LineageBed.Card("unrelated", "Unrelated"),
            ],
            _bed.Book.Lineages,
            [new LiveSession(4242, forkSession, null, null, "busy", "cli", Forked)],
            _bed.Book.Gauge,
            200_000);

        Assert.Multiple(() =>
        {
            Assert.That(nodes.Select(node => (node.Key, node.Depth, node.State, node.IsGone)), Is.EqualTo(new[]
            {
                ("archived-parent", 0, "gone", true),
                ("orphan", 1, "none", false),
                ("root", 0, "none", false),
                ("fork-a", 1, "working", false),
                ("grandchild", 2, "none", false),
                ("fork-gone", 1, "gone", true),
            }));
            Assert.That(nodes.Single(node => node.Key == "fork-gone").Title, Is.EqualTo("Fork that was deleted"));
            Assert.That(nodes.Single(node => node.Key == "archived-parent").Title, Is.EqualTo("Archived parent"));
            Assert.That(nodes.Single(node => node.Key == "root").Context, Is.EqualTo("120k tokens (60%)"));
            Assert.That(nodes.Single(node => node.Key == "fork-a").Fork,
                Is.EqualTo("forked with no checkpoint recorded; parent has taken 6 turns since"));
            Assert.That(nodes.Single(node => node.Key == "root").Fork, Is.Empty);
        });
    }

    [Test]
    public void ForkFacts_NamesTheCheckpointAndTheTurnsBetweenItAndTheFork()
    {
        ForkOrigin origin = new("root", "Root card", LineageBed.ParentSession, "cp-1", "Design settled", Forked, 9, 3, "Importer.", "Fork C");

        string facts = LineageTree.ForkFacts(origin, new Dictionary<string, Workstream>(), _ => null);

        Assert.That(facts, Is.EqualTo("forked 3 turns after checkpoint \"Design settled\""));
    }

    [Test]
    public void Context_ShowsAPercentageOnlyWhenTheWindowsSizeIsGiven()
    {
        Assert.Multiple(() =>
        {
            Assert.That(LineageText.Context(43_300, null), Is.EqualTo("43.3k tokens"));
            Assert.That(LineageText.Context(43_300, 200_000), Is.EqualTo("43.3k tokens (22%)"));
            Assert.That(LineageText.Context(null, 200_000), Is.Empty);
        });
    }

    [Test]
    public void Read_GivesDefaultsWithNoFileAndTheFilesValuesWithOne()
    {
        FeatureSettings settings = new(Path.Combine(_bed.Root, "features"));
        LineageSettings defaults = settings.Read<LineageSettings>(LineageSettings.FeatureName);

        string guide = Path.Combine(_bed.Root, "tidy.md");
        File.WriteAllText(guide, "How this owner likes a tidy.");
        Directory.CreateDirectory(Path.Combine(_bed.Root, "features"));
        File.WriteAllText(settings.PathFor(LineageSettings.FeatureName),
            new JsonObject { ["tidyGuide"] = guide, ["contextWindowTokens"] = 200_000, ["forkStartTimeoutSeconds"] = 20 }.ToJsonString());

        LineageSettings read = settings.Read<LineageSettings>(LineageSettings.FeatureName)
            .Validated(settings.PathFor(LineageSettings.FeatureName), File.Exists);

        Assert.Multiple(() =>
        {
            Assert.That((defaults.TidyGuide, defaults.ContextWindowTokens, defaults.ForkStartTimeoutSeconds), Is.EqualTo(((string?)null, (long?)null, 60)));
            Assert.That((read.TidyGuide, read.ContextWindowTokens, read.ForkStartTimeout), Is.EqualTo(((string?)guide, (long?)200_000, TimeSpan.FromSeconds(20))));
        });
    }

    [Test]
    public void Validated_RefusesAGuideThatIsNotAFullPathOrIsMissingAndSizesThatAreNotPositive()
    {
        string path = Path.Combine(_bed.Root, "features", "lineage.json");

        Assert.Multiple(() =>
        {
            Assert.That(() => new LineageSettings { TidyGuide = "tidy.md" }.Validated(path, _ => true),
                Throws.TypeOf<FeatureSettingsException>().With.Message.Contains("TidyGuide").And.Message.Contains(path));
            Assert.That(() => new LineageSettings { TidyGuide = Path.Combine(_bed.Root, "missing.md") }.Validated(path, File.Exists),
                Throws.TypeOf<FeatureSettingsException>().With.Message.Contains("does not exist"));
            Assert.That(() => new LineageSettings { ContextWindowTokens = 0 }.Validated(path, _ => true),
                Throws.TypeOf<FeatureSettingsException>().With.Message.Contains("ContextWindowTokens"));
            Assert.That(() => new LineageSettings { ForkStartTimeoutSeconds = 0 }.Validated(path, _ => true),
                Throws.TypeOf<FeatureSettingsException>().With.Message.Contains("ForkStartTimeoutSeconds"));
            Assert.That(() => new FeatureSettingsReader(_bed.Root).ReadWithUnknownProperty(), Throws.TypeOf<FeatureSettingsException>());
        });
    }

    [Test]
    public async Task CallAsync_ReturnsTheCallingCardsParentItsForksAndItsOwnCheckpoints()
    {
        await _bed.CheckpointAsync("root", "cp-0", "Before the split", Forked.AddMinutes(-5), turns: 2);
        await _bed.Store.UpdateAsync("fork-a", lineage => lineage with
        {
            Origin = new ForkOrigin("root", "Root card", LineageBed.ParentSession, "cp-0", "Before the split", Forked, 4, 2, "You own the importer.", "Fork A")
            {
                State = ForkState.Started,
            },
            Children = [new ForkChild("grandchild", "Grandchild", Forked.AddMinutes(2)), new ForkChild("deleted", "Deleted fork", Forked.AddMinutes(3))],
            Checkpoints = [new Checkpoint("cp-a", "Importer shaped", CheckpointKind.Compaction, Forked.AddMinutes(9), "s", null, null, 7, 9_000)
            {
                SummaryPath = @"C:\data\cards\fork-a\lineage\cp-a-summary.md",
            }],
        }, CancellationToken.None);

        LineageTool tool = new(_bed.Store, new FixedCards(
            new NoteCard("root", "Root card (renamed)", "Doing", "Work", false, "s-root", CardSessionState.Idle),
            new NoteCard("grandchild", "Grandchild", "Doing", "Work", false, "s-grand", CardSessionState.Working)));

        JsonObject result = await tool.CallAsync(new McpSession("s-fork", "fork-a", "Fork A"), [], CancellationToken.None);
        JsonNode body = JsonNode.Parse((string)result["content"]![0]!["text"]!)!;

        Assert.Multiple(() =>
        {
            Assert.That((bool)result["isError"]!, Is.False);
            Assert.That(((string?)body["card"], (string?)body["title"]), Is.EqualTo(("fork-a", "Fork A")));
            Assert.That(((string?)body["parent"]!["card"], (string?)body["parent"]!["title"], (string?)body["parent"]!["session"]),
                Is.EqualTo(("root", "Root card (renamed)", "idle")));
            Assert.That(((string?)body["parent"]!["checkpoint"]!["id"], (string?)body["parent"]!["checkpoint"]!["name"],
                    (int?)body["parent"]!["checkpoint"]!["parentTurnsAfterIt"]),
                Is.EqualTo(("cp-0", "Before the split", (int?)2)));
            Assert.That((string?)body["parent"]!["role"], Is.EqualTo("You own the importer."));
            Assert.That(body["children"]!.AsArray().Select(child => ((string?)child!["card"], (string?)child["session"])),
                Is.EqualTo(new[] { ("grandchild", "working"), ("deleted", "gone") }));
            Assert.That(body["checkpoints"]!.AsArray().Select(checkpoint => ((string?)checkpoint!["id"], (string?)checkpoint["kind"],
                    (int?)checkpoint["turns"], (string?)checkpoint["summaryPath"])),
                Is.EqualTo(new[] { ("cp-a", "compaction", (int?)7, @"C:\data\cards\fork-a\lineage\cp-a-summary.md") }));
            Assert.That(tool.Descriptor["name"]!.GetValue<string>(), Is.EqualTo("lineage"));
        });
    }

    [Test]
    public async Task CallAsync_ForACardWithNoLineageSaysSoWithEmptyFacts()
    {
        JsonObject result = await new LineageTool(_bed.Store, new FixedCards()).CallAsync(new McpSession("s", "plain", "Plain card"), [],
            CancellationToken.None);
        JsonNode body = JsonNode.Parse((string)result["content"]![0]!["text"]!)!;

        Assert.Multiple(() =>
        {
            Assert.That(body["parent"], Is.Null);
            Assert.That(body["children"]!.AsArray(), Is.Empty);
            Assert.That(body["checkpoints"]!.AsArray(), Is.Empty);
        });
    }

    [Test]
    public void Contribute_LeavesACardThatWasNeverForkedAlone()
    {
        LaunchDraft draft = new(new LaunchSpec("eeeeeeee-1111-4222-8333-444455556666", LaunchMode.FirstRun, "claude.exe", @"C:\work\repo", "Plain", "Begin.", []),
            "plain", "launch");

        new LineageLaunchContributor(_bed.Book).Contribute(draft);

        Assert.Multiple(() =>
        {
            Assert.That(draft.Environment.ContainsKey(LineageText.RoleVariable), Is.False);
            Assert.That(draft.OpeningFacts, Is.Empty);
        });
    }

    [Test]
    public void Append_RoundTripsTheSessionARunWasForkedFrom()
    {
        RunLog log = new(Path.Combine(_bed.Root, "runs.jsonl"));
        SessionRun fork = Run() with { ForkedFromSessionId = LineageBed.ParentSession };

        log.Append(Run());
        log.Append(fork);

        Assert.That(log.Read().Select(run => run.ForkedFromSessionId), Is.EqualTo(new[] { null, LineageBed.ParentSession }));
    }

    [Test]
    public void Read_StillReadsALineWrittenBeforeForksWereRecorded()
    {
        string path = Path.Combine(_bed.Root, "runs.jsonl");

        File.WriteAllText(path,
            """{"id":"5b0c7a44-0d2e-4c4b-9c55-0a6f3d2e1b10","claudeSessionId":"3f2b1c40-9d5e-4a10-8b77-2c9e1d4a55aa","workstreamKey":"contact-forms","workingDirectory":"C:\\work\\repo","transcriptPath":null,"launchMode":"FirstRun","openingPrompt":"Carry on.","tabTitle":"Contact form validation","colorHex":"#208DD7","startedUtc":"2026-08-26T09:00:00+00:00","endedUtc":null,"shimProcessId":4242,"claudeProcessId":8080,"exitCode":null,"exitReason":"Unknown"}"""
            + Environment.NewLine);

        SessionRun run = new RunLog(path).Read().Single();

        Assert.That((run.WorkstreamKey, run.ClaudeSessionId, run.ForkedFromSessionId),
            Is.EqualTo(("contact-forms", "3f2b1c40-9d5e-4a10-8b77-2c9e1d4a55aa", (string?)null)));
    }

    private static SessionRun Run() =>
        new(Guid.NewGuid(), "3f2b1c40-9d5e-4a10-8b77-2c9e1d4a55aa", "contact-forms", @"C:\work\repo", null,
            SessionLaunchMode.FirstRun, "Carry on.", "Contact form validation", "#208DD7",
            new DateTimeOffset(2026, 8, 26, 9, 0, 0, TimeSpan.Zero), null, 4242, 8080, null, SessionExitReason.Unknown);

    private sealed class FixedCards(params NoteCard[] cards) : ICardDirectory
    {
        public Task<IReadOnlyList<NoteCard>> CardsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<NoteCard>>(cards);
    }

    private sealed class FeatureSettingsReader(string root)
    {
        public LineageSettings ReadWithUnknownProperty()
        {
            string directory = Path.Combine(root, "strict");
            Directory.CreateDirectory(directory);
            FeatureSettings settings = new(directory);
            File.WriteAllText(settings.PathFor(LineageSettings.FeatureName), """{"tidyGuidePath":"C:\\guides\\tidy.md"}""");

            return settings.Read<LineageSettings>(LineageSettings.FeatureName);
        }
    }
}
