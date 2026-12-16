using Theseus.Core.Domain;
using Theseus.Core.Launching;
using Theseus.Core.Lineage;
using Theseus.Core.Mailbox;
using Theseus.Core.Sessions;

namespace Theseus.Tests.Lineage;

[TestFixture]
public class SplitServiceTests
{
    private const string Parent = LineageBed.ParentKey;

    private LineageBed _bed = null!;
    private SessionsSeen _seen = null!;
    private FakeHost _host = null!;
    private bool _transcriptExists;

    [SetUp]
    public void SetUp()
    {
        _bed = new LineageBed();
        _seen = new SessionsSeen(Path.Combine(_bed.Root, "sessions-seen"));
        _host = new FakeHost(_bed, _seen);
        _transcriptExists = true;
        _bed.Book.SetCards([LineageBed.Card(Parent, "Parent card", LineageBed.ParentSession)]);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private SplitService Service(TimeSpan? timeout = null) =>
        new(_host, _bed.Store, _bed.Book, _seen, _ => _transcriptExists, () => _bed.Now, timeout ?? TimeSpan.FromSeconds(20));

    [Test]
    public async Task SplitAsync_MakesACardPerChildRecordsItsLineageAndStartsEachAsAForkInTurn()
    {
        _bed.Book.SetGauge(new SessionGauge(LineageBed.ParentSession, 9, 43_300, null, 4_096));
        Checkpoint checkpoint = await _bed.CheckpointAsync(Parent, "cp-1", "Design settled", _bed.Now.AddMinutes(-20), turns: 6);
        List<SplitChildOutcome> reported = [];

        SplitOutcome outcome = await Service().SplitAsync(Parent,
            [new SplitChild("Fork C", "You own the importer."), new SplitChild("Fork D", "You own the exporter.")],
            new ImmediateProgress(reported.Add), CancellationToken.None);

        CardLineage parent = await _bed.Store.ReadAsync(Parent, CancellationToken.None);
        ForkOrigin origin = (await _bed.Store.ReadAsync("fork-c", CancellationToken.None)).Origin!;

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Refusal, Is.Null);
            Assert.That(outcome.Children.Select(child => (child.Title, child.CardKey, child.State)),
                Is.EqualTo(new[] { ("Fork C", (string?)"fork-c", ForkState.Started), ("Fork D", (string?)"fork-d", ForkState.Started) }));
            Assert.That(reported, Is.EqualTo(outcome.Children));
            Assert.That(_host.Events, Is.EqualTo(new[] { "create fork-c", "start fork-c", "create fork-d", "start fork-d" }),
                "one fork is made and started before the next is touched");
            Assert.That(_host.Requests.Select(request => (request.Parent.Key, request.Title, request.Role)),
                Is.EqualTo(new[] { (Parent, "Fork C", "You own the importer."), (Parent, "Fork D", "You own the exporter.") }));
            Assert.That(_host.ForkedFrom, Is.All.EqualTo(LineageBed.ParentSession));

            Assert.That((origin.ParentKey, origin.ParentTitle, origin.ParentSessionId), Is.EqualTo((Parent, "Parent card", LineageBed.ParentSession)));
            Assert.That((origin.CheckpointId, origin.CheckpointName), Is.EqualTo(((string?)checkpoint.Id, (string?)"Design settled")));
            Assert.That((origin.ForkedUtc, origin.ParentTurnsAtFork, origin.ParentTurnsSinceCheckpoint), Is.EqualTo((_bed.Now, 9, (int?)3)));
            Assert.That((origin.Role, origin.RoleName), Is.EqualTo(("You own the importer.", "Fork C")));
            Assert.That((origin.State, origin.MintedSessionId, origin.SeenSessionId, origin.LaunchId),
                Is.EqualTo((ForkState.Started, (string?)_host.Minted["fork-c"], (string?)_host.Minted["fork-c"], (string?)"launch-fork-c")));
            Assert.That(parent.Children.Select(child => (child.Key, child.Title, child.ForkedUtc)),
                Is.EqualTo(new[] { ("fork-c", "Fork C", _bed.Now), ("fork-d", "Fork D", _bed.Now) }));
            Assert.That(_bed.Book.Lineage("fork-d").Origin!.State, Is.EqualTo(ForkState.Started));
        });
    }

    [Test]
    public async Task SplitAsync_GivesTheForksLaunchItsOpeningAndItsRoleAndWithdrawsTheOpeningAfterwards()
    {
        await Service().SplitAsync(Parent, [new SplitChild("Fork C", "  You own the importer.  ")], null, CancellationToken.None);

        (string? opening, string? role) = _host.Contributed["fork-c"];

        LaunchDraft later = new(new LaunchSpec("eeeeeeee-1111-4222-8333-444455556666", LaunchMode.FirstRun, "claude.exe", @"C:\work\repo", "Fork C", "", [])
        {
            ForkFromSessionId = LineageBed.ParentSession,
        }, "fork-c", "later");
        new LineageLaunchContributor(_bed.Book).Contribute(later);

        Assert.Multiple(() =>
        {
            Assert.That(opening, Is.EqualTo(
                "You are now card \"Fork C\" (fork-c), a fork of card \"Parent card\" (parent-card) made at 2030-01-02 09:00 UTC. You own the importer."));
            Assert.That(role, Is.EqualTo("Fork C"));
            Assert.That(later.OpeningFacts, Is.Empty, "the opening belongs to the launch that made the fork, not to a later one");
            Assert.That(later.Environment[LineageText.RoleVariable], Is.EqualTo("Fork C"), "every later launch of the card still names its role");
        });
    }

    [Test]
    public async Task SplitAsync_LeavesAFailedForksCardInPlaceMarkedWithTheReasonAndStillStartsTheRest()
    {
        _host.Fails["fork-c"] = "The session to fork was not found.";

        SplitOutcome outcome = await Service().SplitAsync(Parent,
            [new SplitChild("Fork C", "Importer."), new SplitChild("Fork D", "Exporter.")], null, CancellationToken.None);

        ForkOrigin failed = (await _bed.Store.ReadAsync("fork-c", CancellationToken.None)).Origin!;

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Children.Select(child => child.State), Is.EqualTo(new[] { ForkState.Failed, ForkState.Started }));
            Assert.That((failed.State, failed.Detail), Is.EqualTo((ForkState.Failed, (string?)"The session to fork was not found.")));
            Assert.That(_host.Cards.Select(card => card.Key), Is.EqualTo(new[] { "fork-c", "fork-d" }), "the failed fork's card is still there");
            Assert.That(outcome.Children[0].Describe(), Is.EqualTo("Fork C: failed. The session to fork was not found."));
        });
    }

    [Test]
    public async Task SplitAsync_MarksAForkWhoseTabWasRefusedAsFailed()
    {
        _host.Refuses["fork-c"] = "Windows Terminal could not be found.";

        SplitOutcome outcome = await Service().SplitAsync(Parent, [new SplitChild("Fork C", "Importer.")], null, CancellationToken.None);

        Assert.That((outcome.Children.Single().State, outcome.Children.Single().Detail),
            Is.EqualTo((ForkState.Failed, (string?)"Windows Terminal could not be found.")));
    }

    [Test]
    public async Task SplitAsync_ShowsASessionThatStartedUnderAnotherIdAsAMismatch()
    {
        _host.SeenAs["fork-c"] = "dddddddd-1111-4222-8333-444455556666";

        SplitOutcome outcome = await Service().SplitAsync(Parent, [new SplitChild("Fork C", "Importer.")], null, CancellationToken.None);
        ForkOrigin origin = (await _bed.Store.ReadAsync("fork-c", CancellationToken.None)).Origin!;

        Assert.Multiple(() =>
        {
            Assert.That(origin.State, Is.EqualTo(ForkState.Mismatch));
            Assert.That((origin.MintedSessionId, origin.SeenSessionId), Is.EqualTo(((string?)_host.Minted["fork-c"], (string?)"dddddddd-1111-4222-8333-444455556666")));
            Assert.That(outcome.Children.Single().Detail, Is.EqualTo(
                $"The board chose session {_host.Minted["fork-c"]} for this fork; the session that started reports dddddddd-1111-4222-8333-444455556666."));
        });
    }

    [Test]
    public async Task SplitAsync_SaysSoWhenNoSessionStartIsSeenInTheTimeAllowed()
    {
        _host.Silent.Add("fork-c");

        SplitOutcome outcome = await Service(TimeSpan.FromMilliseconds(300)).SplitAsync(Parent, [new SplitChild("Fork C", "Importer.")], null,
            CancellationToken.None);

        Assert.That(outcome.Children.Single().State, Is.EqualTo(ForkState.Unconfirmed));
    }

    [Test]
    public async Task SplitAsync_RefusesACardWithNoSessionAMissingTranscriptOrNothingToStart()
    {
        SplitOutcome empty = await Service().SplitAsync(Parent, [], null, CancellationToken.None);
        SplitOutcome unnamed = await Service().SplitAsync(Parent, [new SplitChild("Fork C", "  ")], null, CancellationToken.None);

        _transcriptExists = false;
        SplitOutcome noTranscript = await Service().SplitAsync(Parent, [new SplitChild("Fork C", "Importer.")], null, CancellationToken.None);

        _transcriptExists = true;
        _host.Impediment = "Claude Code could not be found. Set its path in settings.";
        SplitOutcome impeded = await Service().SplitAsync(Parent, [new SplitChild("Fork C", "Importer.")], null, CancellationToken.None);

        _bed.Book.SetCards([LineageBed.Card(Parent, "Parent card")]);
        SplitOutcome noSession = await Service().SplitAsync(Parent, [new SplitChild("Fork C", "Importer.")], null, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(empty.Refusal, Is.EqualTo("A split needs at least one child."));
            Assert.That(unnamed.Refusal, Is.EqualTo("Every child needs a title and a role line."));
            Assert.That(noTranscript.Refusal, Is.EqualTo(
                $"The transcript of this card's session {LineageBed.ParentSession} is not on disk, so it cannot be forked."));
            Assert.That(impeded.Refusal, Is.EqualTo("Claude Code could not be found. Set its path in settings."));
            Assert.That(noSession.Refusal, Is.EqualTo("This card has never had a session, so there is no conversation to fork."));
            Assert.That(_host.Cards, Is.Empty, "a refused split makes no card");
        });
    }

    [Test]
    public async Task ReadinessAsync_SaysAsAFactThatAWorkingParentsForksInheritAnUnfinishedTurn()
    {
        LiveSession working = new(4242, LineageBed.ParentSession, @"C:\work\repo", "sample", "busy", "cli", _bed.Now);

        SplitReadiness busy = await Service().ReadinessAsync(Parent, [working], CancellationToken.None);
        SplitReadiness idle = await Service().ReadinessAsync(Parent, [working with { Status = "idle" }], CancellationToken.None);
        SplitReadiness notRunning = await Service().ReadinessAsync(Parent, [], CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(busy.CanSplit, Is.True);
            Assert.That(busy.Notes, Does.Contain(SplitService.WorkingNote));
            Assert.That(idle.Notes, Has.None.EqualTo(SplitService.WorkingNote));
            Assert.That(notRunning.CanSplit, Is.True, "a fork needs the parent's transcript, not a running parent");
            Assert.That(notRunning.Notes, Does.Contain(SplitService.NoLiveSessionNote));
            Assert.That(notRunning.Notes, Does.Contain("No checkpoint is recorded on this card. Forks take the session as it is now."));
        });
    }

    [Test]
    public async Task ForkCardAsync_StartsACardThatAlreadyExistsAsAForkOpeningWithTheWordsExactlyAsGiven()
    {
        const string opening = "Fix the null total.\nStart with the brief.";
        Workstream card = LineageBed.Card("fix-the-null-total", "Fix the null total");

        SplitChildOutcome outcome = await Service().ForkCardAsync(Parent, card, opening, CancellationToken.None);
        ForkOrigin origin = (await _bed.Store.ReadAsync(card.Key, CancellationToken.None)).Origin!;

        Assert.Multiple(() =>
        {
            Assert.That((outcome.CardKey, outcome.State, outcome.SessionId),
                Is.EqualTo(((string?)card.Key, ForkState.Started, (string?)_host.Minted[card.Key])));
            Assert.That(_host.Events, Is.EqualTo(new[] { "start fix-the-null-total" }), "no card is made: the one given is started");
            Assert.That(_host.ForkedFrom, Is.EqualTo(new[] { LineageBed.ParentSession }));
            Assert.That(_host.Contributed[card.Key], Is.EqualTo(((string?)opening, (string?)"Fix the null total")));
            Assert.That((origin.ParentKey, origin.ParentSessionId, origin.Role, origin.State),
                Is.EqualTo((Parent, LineageBed.ParentSession, opening, ForkState.Started)));
            Assert.That(_bed.Store.ReadAsync(Parent, CancellationToken.None).Result.Children.Select(child => child.Key),
                Is.EqualTo(new[] { card.Key }));
            Assert.That(_bed.Book.ExpectedOpening(card.Key), Is.Null, "the opening is for that one launch");
        });
    }

    [Test]
    public async Task ForkCardAsync_StartsNothingAndRecordsNoLineageWhenTheParentCannotBeForked()
    {
        _transcriptExists = false;
        Workstream card = LineageBed.Card("fix-the-null-total", "Fix the null total");

        SplitChildOutcome outcome = await Service().ForkCardAsync(Parent, card, "Fix the null total.", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((outcome.State, outcome.Detail), Is.EqualTo((ForkState.Failed,
                (string?)$"The transcript of this card's session {LineageBed.ParentSession} is not on disk, so it cannot be forked.")));
            Assert.That(_host.Events, Is.Empty);
            Assert.That(_bed.Store.ReadAsync(card.Key, CancellationToken.None).Result.Origin, Is.Null);
        });
    }

    [Test]
    public async Task ForkCardAsync_MarksTheCardAsAFailedForkWhenItsTabIsRefused()
    {
        Workstream card = LineageBed.Card("fix-the-null-total", "Fix the null total");
        _host.Refuses[card.Key] = "The terminal would not start.";

        SplitChildOutcome outcome = await Service().ForkCardAsync(Parent, card, "Fix the null total.", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((outcome.State, outcome.Detail), Is.EqualTo((ForkState.Failed, (string?)"The terminal would not start.")));
            Assert.That(_bed.Store.ReadAsync(card.Key, CancellationToken.None).Result.Origin!.State, Is.EqualTo(ForkState.Failed));
        });
    }

    private sealed class ImmediateProgress(Action<SplitChildOutcome> report) : IProgress<SplitChildOutcome>
    {
        public void Report(SplitChildOutcome value) => report(value);
    }

    /// <summary>A board that makes cards in memory and "starts" a fork by writing the receipt its hook would.</summary>
    private sealed class FakeHost(LineageBed bed, SessionsSeen seen) : ISplitHost
    {
        public List<Workstream> Cards { get; } = [];

        public List<string> Events { get; } = [];

        public List<ForkCardRequest> Requests { get; } = [];

        public List<string> ForkedFrom { get; } = [];

        public Dictionary<string, string> Minted { get; } = [];

        public Dictionary<string, (string? Opening, string? Role)> Contributed { get; } = [];

        public Dictionary<string, string> Fails { get; } = [];

        public Dictionary<string, string> Refuses { get; } = [];

        public Dictionary<string, string> SeenAs { get; } = [];

        public HashSet<string> Silent { get; } = [];

        public string? Impediment { get; set; }

        public Task<Workstream> CreateCardAsync(ForkCardRequest request, CancellationToken cancellationToken)
        {
            Workstream card = LineageBed.Card(WorkstreamKey.FromTitle(request.Title), request.Title);

            Cards.Add(card);
            Requests.Add(request);
            Events.Add($"create {card.Key}");

            return Task.FromResult(card);
        }

        public Task<ForkStart> StartForkAsync(Workstream child, string parentSessionId, CancellationToken cancellationToken)
        {
            Events.Add($"start {child.Key}");
            ForkedFrom.Add(parentSessionId);

            if (Refuses.TryGetValue(child.Key, out string? refusal))
            {
                return Task.FromResult(ForkStart.Refused(refusal));
            }

            string sessionId = Guid.NewGuid().ToString("D");
            string launchId = $"launch-{child.Key}";
            LaunchDraft draft = new(new LaunchSpec(sessionId, LaunchMode.FirstRun, "claude.exe", child.WorkingDirectory, child.Title, "", [])
            {
                ForkFromSessionId = parentSessionId,
            }, child.Key, launchId);

            new LineageLaunchContributor(bed.Book).Contribute(draft);
            Contributed[child.Key] = (draft.OpeningFacts.SingleOrDefault(),
                draft.Environment.TryGetValue(LineageText.RoleVariable, out string? role) ? role : null);
            Minted[child.Key] = sessionId;

            if (!Fails.ContainsKey(child.Key) && !Silent.Contains(child.Key))
            {
                seen.Write(new SessionSeen(SeenAs.TryGetValue(child.Key, out string? other) ? other : sessionId, "resume", child.Key, launchId, bed.Now));
            }

            return Task.FromResult(new ForkStart(sessionId, launchId, null));
        }

        public Task<string?> FailureOfAsync(ForkStart start, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(Fails.FirstOrDefault(entry => start.LaunchId == $"launch-{entry.Key}").Value);
    }
}
