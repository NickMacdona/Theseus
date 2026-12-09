using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Pack;
using Theseus.Core.Refresh;
using Theseus.Core.Sessions;
using Theseus.Tests.Pack;

namespace Theseus.Tests.PackLaunch;

[TestFixture]
public class StageMoveParticipantTests
{
    private const string Card = "sample-card";
    private const string SessionId = "7a7a7a7a-1111-4222-8333-444455556666";

    private static readonly DateTimeOffset Now = new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    private string _root = string.Empty;
    private PackStages _stages = null!;
    private CardDataStore _store = null!;
    private MessageKinds _kinds = null!;
    private FileSessionMailbox _mailbox = null!;
    private List<string> _lanes = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"theseus-stages-{Guid.NewGuid():N}");
        _stages = new PackStages(PackLoader.Load(TestPacks.Folder("launch")));
        _store = new CardDataStore(Path.Combine(_root, "cards"));
        _kinds = new MessageKinds();
        _kinds.Register(StageMoveParticipant.Kind);
        _mailbox = new FileSessionMailbox(Path.Combine(_root, "mailbox"), _kinds);
        _lanes = ["Doing", "Walk", "Done"];
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    public async Task Gather_TheFirstSightOfACardRecordsItsLaneAndAnnouncesNothing()
    {
        await GatherAsync(Participant(), "Walk");

        Assert.Multiple(async () =>
        {
            Assert.That(_mailbox.Pending(Card), Is.Empty);
            Assert.That(await _store.ReadAsync<StageLane>(Card, StageMoveParticipant.Section, CancellationToken.None),
                Is.EqualTo(new StageLane("Walk")));
        });
    }

    [Test]
    public async Task Gather_AMoveIntoAStageTellsTheCardsRunningSessionOnce()
    {
        StageMoveParticipant participant = Participant();

        await GatherAsync(participant, "Doing");
        await GatherAsync(participant, "walk");
        await GatherAsync(participant, "Walk");

        SessionMessage told = _mailbox.Pending(Card).Single();

        Assert.Multiple(() =>
        {
            Assert.That(told.Kind, Is.EqualTo("pack.stage"));
            Assert.That(told.SessionId, Is.EqualTo(SessionId));
            Assert.That(told.Urgency, Is.EqualTo(MessageUrgency.Normal));
            Assert.That(told.Text, Is.EqualTo(_stages.StageFor("Walk")!.Line));
        });
    }

    [Test]
    public async Task Gather_AMoveAlreadyAnnouncedIsNotAnnouncedAgainAfterARestart()
    {
        await GatherAsync(Participant(), "Doing");
        await GatherAsync(Participant(), "Walk");
        await GatherAsync(Participant(), "Walk");

        Assert.That(_mailbox.Pending(Card), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Gather_AMoveIntoALaneThatIsNoStageAnnouncesNothing()
    {
        StageMoveParticipant participant = Participant();

        await GatherAsync(participant, "Walk");
        await GatherAsync(participant, "Done");

        Assert.That(_mailbox.Pending(Card), Is.Empty);
    }

    [Test]
    public async Task Gather_AMoveWhileNoSessionRunsIsLeftToTheOpeningOfTheNextLaunch()
    {
        StageMoveParticipant participant = Participant();

        await GatherAsync(participant, "Doing", live: false);
        await GatherAsync(participant, "Walk", live: false);
        await GatherAsync(participant, "Walk");

        Assert.Multiple(async () =>
        {
            Assert.That(_mailbox.Pending(Card), Is.Empty);
            Assert.That(await _store.ReadAsync<StageLane>(Card, StageMoveParticipant.Section, CancellationToken.None),
                Is.EqualTo(new StageLane("Walk")));
        });
    }

    [Test]
    public async Task Gather_SaysOnceWhichStagesAreNotLanes()
    {
        StageMoveParticipant participant = Participant();

        List<string> first = await GatherAsync(participant, "Doing");
        List<string> second = await GatherAsync(participant, "Doing");

        Assert.Multiple(() =>
        {
            Assert.That(first.Single(), Does.Contain("Nowhere").And.Not.Contain("Walk"));
            Assert.That(second, Is.Empty);
        });
    }

    private StageMoveParticipant Participant() => new(_stages, _store, _mailbox, _kinds, () => _lanes);

    private static async Task<List<string>> GatherAsync(StageMoveParticipant participant, string column, bool live = true)
    {
        Workstream card = new(Card, "Sample card", "#208DD7", false, @"C:\work", [], "Carry on.", 0, column, false, false, false,
            SessionId, [], null, Now);
        IReadOnlyList<LiveSession> sessions = live ? [new LiveSession(4242, SessionId, @"C:\work", "card", "busy", "cli", Now)] : [];
        NoticeSurface surface = new();

        (await participant.GatherAsync(new BoardSnapshot([card], sessions, Now), CancellationToken.None))(surface);

        return surface.Notices;
    }

    private sealed class NoticeSurface : IBoardSurface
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
