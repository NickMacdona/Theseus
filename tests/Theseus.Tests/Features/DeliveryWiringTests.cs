using Theseus.App.Features.Delivery;
using Theseus.App.Services;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Launching;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Core.Transcripts;
using Theseus.Tests.Pack;
using Theseus.Tests.Transcripts;
using Theseus.Tests.Views;

namespace Theseus.Tests.Features;

[TestFixture]
public class DeliveryWiringTests
{
    private const string Card = "contact-forms";
    private const string SessionId = "11111111-2222-3333-4444-555555555555";

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private string _root = string.Empty;
    private TheseusPaths _paths = null!;
    private FileSessionMailbox _mailbox = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-delivery-{Guid.NewGuid():N}");
        _paths = new TheseusPaths(Path.Combine(_root, "data"), Path.Combine(_root, "claude-home"));
        Directory.CreateDirectory(Path.Combine(_paths.ProjectsDirectory, "sample-project"));

        MessageKinds kinds = new();
        kinds.Register(new MessageKindInfo("sample.note", MessageUrgency.Normal, DeliverMidTurn: true));
        _mailbox = new FileSessionMailbox(_paths.MailboxRoot, kinds);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    [Test]
    public async Task Confirmation_MarksADeliveredMessageSeenAtTheTimeOfTheLineThatCarriesItsToken()
    {
        SessionMessage note = await Delivered();
        DeliveryConfirmation confirmation = new(_mailbox, () => Now);

        confirmation.OnLines(MainTranscript(), [Line($"[board:{note.Id}] A note.", "2026-12-01T09:05:00Z")]);

        Assert.That(_mailbox.Delivered(Card).Single().SeenUtc, Is.EqualTo(Now.AddMinutes(5)));
    }

    [Test]
    public async Task Confirmation_KeepsTheFirstSightingWhenTheLineIsDeliveredAgain()
    {
        SessionMessage note = await Delivered();
        DeliveryConfirmation confirmation = new(_mailbox, () => Now);

        confirmation.OnLines(MainTranscript(), [Line($"[board:{note.Id}] A note.", "2026-12-01T09:05:00Z")]);
        confirmation.OnLines(MainTranscript(), [Line($"quoting [board:{note.Id}] later", "2026-12-01T10:00:00Z")]);

        Assert.That(_mailbox.Delivered(Card).Single().SeenUtc, Is.EqualTo(Now.AddMinutes(5)));
    }

    [Test]
    public async Task Confirmation_IgnoresATokenInASubAgentsTranscriptAndATokenItDoesNotKnow()
    {
        SessionMessage note = await Delivered();
        DeliveryConfirmation confirmation = new(_mailbox, () => Now);

        confirmation.OnLines(new TranscriptSource(SessionId, "agent-1", "agent.jsonl"), [Line($"[board:{note.Id}] quoted", "2026-12-01T09:05:00Z")]);
        confirmation.OnLines(MainTranscript(), [Line("[board:never-sent] and [board:] and [board", "2026-12-01T09:05:00Z")]);

        Assert.That(_mailbox.Delivered(Card).Single().SeenUtc, Is.Null);
    }

    [Test]
    public async Task Pump_FollowsTheSessionsOfTheCardsOnTheBoardAndStopsWhenACardLetsGoOfOne()
    {
        TranscriptFollower follower = new(_paths, _paths.TranscriptOffsetsFile);
        RecordingObserver observer = new();
        follower.Subscribe(observer);
        TranscriptPumpParticipant pump = new(follower);
        RecordingSurface surface = new();

        Append("""{"type":"user","uuid":"u-1","sessionId":"s"}""");
        (await pump.GatherAsync(Snapshot(SessionId), CancellationToken.None))(surface);
        Assert.That(observer.Uuids, Is.EqualTo(new[] { "u-1" }));

        Append("""{"type":"user","uuid":"u-2","sessionId":"s"}""");
        (await pump.GatherAsync(Snapshot(null), CancellationToken.None))(surface);

        Assert.That(observer.Uuids, Is.EqualTo(new[] { "u-1" }), "a session no card names is no longer followed");
        Assert.That(surface.Notices, Is.Empty);
    }

    [Test]
    public async Task Pump_ReportsAnObserverThatFailedOnTheBoardAndStillFeedsTheOthers()
    {
        TranscriptFollower follower = new(_paths, _paths.TranscriptOffsetsFile);
        RecordingObserver observer = new();
        follower.Subscribe(new ThrowingObserver());
        follower.Subscribe(observer);
        RecordingSurface surface = new();

        Append("""{"type":"user","uuid":"u-1","sessionId":"s"}""");
        (await new TranscriptPumpParticipant(follower).GatherAsync(Snapshot(SessionId), CancellationToken.None))(surface);

        Assert.Multiple(() =>
        {
            Assert.That(surface.Notices.Single(), Does.Contain(nameof(ThrowingObserver)).And.Contain("observer failure for the test"));
            Assert.That(observer.Uuids, Is.EqualTo(new[] { "u-1" }));
        });
    }

    [Test]
    public void PackReport_DoesNotStandInTheWayOfLaunchingWithNoPackOrALoadedOne()
    {
        PackBinding loaded = PackLoader.Load(TestPacks.Folder("synthetic"));

        Assert.Multiple(() =>
        {
            Assert.That(PackReport.Blocking(PackBinding.None.Instance), Is.Null);
            Assert.That(PackReport.Blocking(loaded), Is.Null);
            Assert.That(PackReport.Describe(PackBinding.None.Instance), Does.Contain("No pack is configured"));
            Assert.That(PackReport.Describe(loaded), Does.Contain("'synthetic'"));
        });
    }

    [TestCase("invalid-bad-schema")]
    [TestCase("invalid-missing-script")]
    [TestCase("invalid-missing-manifest")]
    public void PackReport_BlocksLaunchingForAnInvalidPackAndListsEveryError(string pack)
    {
        PackBinding.Invalid invalid = (PackBinding.Invalid)PackLoader.Load(TestPacks.Folder(pack));

        string blocking = PackReport.Blocking(invalid)!;

        Assert.Multiple(() =>
        {
            Assert.That(invalid.Errors, Is.Not.Empty);
            Assert.That(invalid.Errors.Select(error => error.Message), Is.All.Matches<string>(blocking.Contains));
            Assert.That(blocking, Does.Contain(invalid.Directory));
            Assert.That(PackReport.Describe(invalid), Is.EqualTo(blocking), "an invalid pack is never described as no pack");
        });
    }

    [Test]
    public async Task Blocked_StopsEveryLaunchThroughTheImpedimentAndSaysWhy()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        const string reason = "The pack at <pack> is not valid. [$.name] A pack needs a name.";

        fixture.Launcher.Blocked = reason;
        string? launched = fixture.Launcher.Launch(Workstream(SessionId));

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Launcher.Impediment, Is.EqualTo(reason));
            Assert.That(fixture.Launcher.CanLaunch, Is.False);
            Assert.That(launched, Is.Null);
            Assert.That(fixture.Launcher.LastRefusal, Does.Contain(reason));
        });
    }

    [Test]
    public void BoardEvents_IncludeTheToolCallEventExactlyWhenMidTurnDeliveryIsOn()
    {
        Assert.That(PerLaunchSettings.BoardEvents.Contains(HookEvents.PostToolUse), Is.EqualTo(PerLaunchSettings.DeliverMidTurn));
        Assert.That(PerLaunchSettings.BoardEvents, Is.SupersetOf(new[] { HookEvents.Stop, HookEvents.UserPromptSubmit, HookEvents.SessionStart }));
    }

    private async Task<SessionMessage> Delivered()
    {
        SessionMessage note = new(SessionMessage.NewId(), Card, null, "sample.note", "A note.", Now, null, MessageUrgency.Normal, null);

        await _mailbox.EnqueueAsync(note, CancellationToken.None);
        _mailbox.Claim(Card, SessionId, HookEvents.UserPromptSubmit, Now);

        return note;
    }

    private void Append(string line) =>
        File.AppendAllText(Path.Combine(_paths.ProjectsDirectory, "sample-project", SessionId + ".jsonl"), line + "\n");

    private static TranscriptSource MainTranscript() => new(SessionId, null, "main.jsonl");

    private static TranscriptLine Line(string text, string timestamp) =>
        TranscriptLine.TryParse($$$"""{"type":"attachment","uuid":"u-1","timestamp":"{{{timestamp}}}","attachment":{"content":["{{{text}}}"]}}""")!;

    private static BoardSnapshot Snapshot(string? sessionId) => new([Workstream(sessionId)], [], Now);

    private static Workstream Workstream(string? sessionId) =>
        new(Card, "Contact forms", "#208DD7", false, @"C:\work\repo", [], "Carry on.", 0, "Doing", false, false, false,
            sessionId, [], null, Now);

    private sealed class RecordingSurface : IBoardSurface
    {
        public List<string> Notices { get; } = [];

        public void SetFacet(string cardKey, CardFacet facet)
        {
        }

        public void ClearFacet(string cardKey, string slot)
        {
        }

        public void Notice(string text) => Notices.Add(text);
    }
}
