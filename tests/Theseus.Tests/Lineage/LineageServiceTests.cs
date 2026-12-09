using Theseus.Core.Lineage;
using Theseus.Core.Mailbox;

namespace Theseus.Tests.Lineage;

[TestFixture]
public class LineageServiceTests
{
    private const string Parent = LineageBed.ParentKey;
    private const string ChildA = "fork-a";
    private const string ChildB = "fork-b";

    private static readonly DateTimeOffset Forked = new(2030, 1, 2, 8, 0, 0, TimeSpan.Zero);

    private LineageBed _bed = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new LineageBed();
        _bed.Book.SetCards(
        [
            LineageBed.Card(Parent, "Parent card", LineageBed.ParentSession),
            LineageBed.Card(ChildA, "Fork A", "a1a1a1a1-1111-4222-8333-444455556666"),
            LineageBed.Card(ChildB, "Fork B", "b2b2b2b2-1111-4222-8333-444455556666"),
        ]);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task RecordCheckpointAsync_RecordsWhereTheSessionIsNowUnderTheOwnersName()
    {
        _bed.Book.SetGauge(new SessionGauge(LineageBed.ParentSession, 7, 43_300, "0f0f0f0f-1111-4222-8333-444455556666", 2_048));

        LineageOutcome outcome = await _bed.Service.RecordCheckpointAsync(Parent, "  Design settled  ", CancellationToken.None);
        Checkpoint checkpoint = (await _bed.Store.ReadAsync(Parent, CancellationToken.None)).Checkpoints.Single();

        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(LineageOutcome.Ok("Recorded checkpoint \"Design settled\" at 7 turns.")));
            Assert.That((checkpoint.Name, checkpoint.Kind, checkpoint.AtUtc), Is.EqualTo(("Design settled", CheckpointKind.Owner, _bed.Now)));
            Assert.That((checkpoint.SessionId, checkpoint.LineUuid, checkpoint.ByteOffset),
                Is.EqualTo((LineageBed.ParentSession, "0f0f0f0f-1111-4222-8333-444455556666", (long?)2_048)));
            Assert.That((checkpoint.Turns, checkpoint.ContextTokens, checkpoint.SummaryPath), Is.EqualTo((7, (long?)43_300, (string?)null)));
            Assert.That(_bed.Mailbox.Pending(Parent), Is.Empty, "recording a checkpoint sends the session nothing");
            Assert.That(_bed.Book.Lineage(Parent).Checkpoints, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task RecordCheckpointAsync_RefusesACardWithNoSessionOrNoName()
    {
        _bed.Book.SetCards([LineageBed.Card(Parent, "Parent card", LineageBed.ParentSession), LineageBed.Card("never-run", "Never run")]);

        LineageOutcome unnamed = await _bed.Service.RecordCheckpointAsync(Parent, "   ", CancellationToken.None);
        LineageOutcome noSession = await _bed.Service.RecordCheckpointAsync("never-run", "A name", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(unnamed, Is.EqualTo(LineageOutcome.Refused("A checkpoint needs a name.")));
            Assert.That(noSession, Is.EqualTo(LineageOutcome.Refused("This card has no session to record a checkpoint of.")));
        });
    }

    [Test]
    public async Task AskForTidyAsync_SendsTheCardsSessionOneFactAndTheGuidesPath()
    {
        _bed.Settings = new LineageSettings { TidyGuide = @"C:\guides\tidy.md" };

        LineageOutcome outcome = await _bed.Service.AskForTidyAsync(Parent, CancellationToken.None);
        SessionMessage message = _bed.Mailbox.Pending(Parent).Single();

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Done, Is.True);
            Assert.That(message.Text, Is.EqualTo(@"The owner asked for a tidy of this card. Guide: C:\guides\tidy.md."));
            Assert.That((message.Kind, message.SessionId, message.Urgency), Is.EqualTo((LineageText.TidyKind, LineageBed.ParentSession, MessageUrgency.Normal)));
            Assert.That(_bed.Kinds.Require(LineageText.TidyKind).DeliverMidTurn, Is.True);
        });
    }

    [Test]
    public async Task AskForTidyAsync_SendsTheFactAloneWhenNoGuideIsSet()
    {
        await _bed.Service.AskForTidyAsync(Parent, CancellationToken.None);

        Assert.That(_bed.Mailbox.Pending(Parent).Single().Text, Is.EqualTo("The owner asked for a tidy of this card."));
    }

    [Test]
    public async Task TellForksOfNewCheckpointsAsync_TellsEachForkOnceWithTheSummarysPath()
    {
        await _bed.ForkAsync(Parent, "Parent card", ChildA, "Fork A", Forked, parentTurnsAtFork: 4);
        await _bed.ForkAsync(Parent, "Parent card", ChildB, "Fork B", Forked, parentTurnsAtFork: 4);
        await _bed.CheckpointAsync(Parent, "cp-1", "Design settled", Forked.AddMinutes(30), turns: 9, CheckpointKind.Compaction, @"C:\data\cards\parent-card\lineage\cp-1-summary.md");

        int first = await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);
        int second = await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);

        SessionMessage toA = _bed.Pending(ChildA).Single();

        Assert.Multiple(() =>
        {
            Assert.That((first, second), Is.EqualTo((2, 0)));
            Assert.That(toA.Text, Is.EqualTo(
                "Parent card \"Parent card\" (parent-card) recorded checkpoint \"Design settled\" at 2030-01-02 08:30 UTC, "
                + @"5 turns after this card was forked from it. Summary: C:\data\cards\parent-card\lineage\cp-1-summary.md."));
            Assert.That(toA.SessionId, Is.Null, "whichever session the fork's card runs next is told");
            Assert.That(_bed.Pending(ChildB), Has.Count.EqualTo(1));
            Assert.That(_bed.Kinds.Require(LineageText.SinceForkKind),
                Is.EqualTo(new MessageKindInfo(LineageText.SinceForkKind, MessageUrgency.Normal, DeliverMidTurn: true)));
            Assert.That(_bed.Pending(Parent), Is.Empty);
        });
    }

    [Test]
    public async Task TellForksOfNewCheckpointsAsync_DoesNotTellAgainAfterARestart()
    {
        await _bed.ForkAsync(Parent, "Parent card", ChildA, "Fork A", Forked);
        await _bed.CheckpointAsync(Parent, "cp-1", "Design settled", Forked.AddMinutes(30));
        await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);
        _bed.Mailbox.Claim(ChildA, "a1a1a1a1-1111-4222-8333-444455556666", HookEvents.UserPromptSubmit, _bed.Now);

        LineageBook restarted = new();
        restarted.SetCards(_bed.Book.Cards);
        restarted.PutAll(await _bed.Store.ReadAllAsync(CancellationToken.None));

        int again = await _bed.NewService(restarted).TellForksOfNewCheckpointsAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(again, Is.Zero);
            Assert.That(_bed.Pending(ChildA), Is.Empty);
            Assert.That(restarted.Lineage(ChildA).Origin!.ToldCheckpointIds, Is.EqualTo(new[] { "cp-1" }));
        });
    }

    [Test]
    public async Task TellForksOfNewCheckpointsAsync_FindsAMessageSentJustBeforeACrashInTheMailboxAndDoesNotSendASecond()
    {
        await _bed.ForkAsync(Parent, "Parent card", ChildA, "Fork A", Forked);
        await _bed.CheckpointAsync(Parent, "cp-1", "Design settled", Forked.AddMinutes(30));
        await _bed.Mailbox.EnqueueAsync(_bed.Kinds.Create(ChildA, null, LineageText.SinceForkKind, "Sent before the crash.", _bed.Now) with
        {
            Attributes = new Dictionary<string, string> { [LineageText.CheckpointAttribute] = "cp-1" },
        }, CancellationToken.None);

        int sent = await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(sent, Is.Zero);
            Assert.That(_bed.Pending(ChildA).Select(message => message.Text), Is.EqualTo(new[] { "Sent before the crash." }));
            Assert.That(_bed.Book.Lineage(ChildA).Origin!.ToldCheckpointIds, Is.EqualTo(new[] { "cp-1" }));
        });
    }

    [Test]
    public async Task TellForksOfNewCheckpointsAsync_TellsAForkOfAForkOnlyOfItsOwnParentsCheckpoints()
    {
        await _bed.ForkAsync(Parent, "Parent card", ChildA, "Fork A", Forked);
        await _bed.ForkAsync(ChildA, "Fork A", ChildB, "Fork B", Forked.AddMinutes(5));
        await _bed.CheckpointAsync(Parent, "cp-root", "Root moved on", Forked.AddMinutes(30));

        await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Pending(ChildA), Has.Count.EqualTo(1));
            Assert.That(_bed.Pending(ChildB), Is.Empty, "the root's checkpoint is not passed down to a fork of its fork");
        });

        await _bed.CheckpointAsync(ChildA, "cp-a", "Fork A moved on", Forked.AddMinutes(40));
        await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);

        Assert.That(_bed.Pending(ChildB).Single().Text, Does.StartWith("Parent card \"Fork A\" (fork-a) recorded checkpoint \"Fork A moved on\""));
    }

    [Test]
    public async Task TellForksOfNewCheckpointsAsync_SkipsACheckpointTheForkAlreadyInheritedAndAForkThatNeverStarted()
    {
        await _bed.ForkAsync(Parent, "Parent card", ChildA, "Fork A", Forked);
        await _bed.ForkAsync(Parent, "Parent card", ChildB, "Fork B", Forked, state: ForkState.Failed);
        await _bed.CheckpointAsync(Parent, "cp-before", "Before the split", Forked.AddMinutes(-10));

        int sent = await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);

        await _bed.CheckpointAsync(Parent, "cp-after", "After the split", Forked.AddMinutes(10));
        await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(sent, Is.Zero);
            Assert.That(_bed.Pending(ChildA), Has.Count.EqualTo(1));
            Assert.That(_bed.Pending(ChildB), Is.Empty);
        });
    }

    [Test]
    public async Task TellForksOfNewCheckpointsAsync_PointsAtTheParentsHandoverForACheckpointWithNoSummary()
    {
        _bed.Handover = card => card.Key == Parent ? @"C:\work\repo\HANDOFF-parent-card.md" : null;
        await _bed.ForkAsync(Parent, "Parent card", ChildA, "Fork A", Forked, parentTurnsAtFork: 2);
        await _bed.CheckpointAsync(Parent, "cp-1", "Decided by hand", Forked.AddMinutes(30), turns: 3);

        await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);

        Assert.That(_bed.Pending(ChildA).Single().Text, Is.EqualTo(
            "Parent card \"Parent card\" (parent-card) recorded checkpoint \"Decided by hand\" at 2030-01-02 08:30 UTC, "
            + @"1 turn after this card was forked from it. Handover: C:\work\repo\HANDOFF-parent-card.md."));
    }

    [Test]
    public async Task TellForksOfNewCheckpointsAsync_SendsTheFactAloneWhenThereIsNeitherSummaryNorHandover()
    {
        await _bed.ForkAsync(Parent, "Parent card", ChildA, "Fork A", Forked);
        await _bed.CheckpointAsync(Parent, "cp-1", "Decided by hand", Forked.AddMinutes(30));

        await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);

        Assert.That(_bed.Pending(ChildA).Single().Text, Is.EqualTo(
            "Parent card \"Parent card\" (parent-card) recorded checkpoint \"Decided by hand\" at 2030-01-02 08:30 UTC, "
            + "0 turns after this card was forked from it."));
    }

    [Test]
    public async Task TellForksOfNewCheckpointsAsync_WaitsForACompactionsSummaryAndStopsWaitingAfterTheGrace()
    {
        await _bed.ForkAsync(Parent, "Parent card", ChildA, "Fork A", Forked);
        await _bed.CheckpointAsync(Parent, "cp-1", "Compaction (auto)", _bed.Now.AddSeconds(-5), kind: CheckpointKind.Compaction);

        int early = await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);
        _bed.Now += LineageService.SummaryGrace;
        int late = await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);

        Assert.That((early, late), Is.EqualTo((0, 1)));
    }

    [Test]
    public async Task TellForksAsync_SendsTheChosenCheckpointAgainWhenTheOwnerAsks()
    {
        await _bed.ForkAsync(Parent, "Parent card", ChildA, "Fork A", Forked);
        await _bed.CheckpointAsync(Parent, "cp-1", "Design settled", Forked.AddMinutes(30));
        await _bed.Service.TellForksOfNewCheckpointsAsync(CancellationToken.None);

        LineageOutcome told = await _bed.Service.TellForksAsync(Parent, "cp-1", CancellationToken.None);
        LineageOutcome unknown = await _bed.Service.TellForksAsync(Parent, "cp-missing", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(told, Is.EqualTo(LineageOutcome.Ok("Told 1 fork.")));
            Assert.That(_bed.Pending(ChildA), Has.Count.EqualTo(2));
            Assert.That(unknown.Done, Is.False);
            Assert.That(_bed.Book.Lineage(ChildA).Origin!.ToldCheckpointIds, Is.EqualTo(new[] { "cp-1" }));
        });
    }
}
