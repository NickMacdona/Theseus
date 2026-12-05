using Theseus.App.ViewModels;
using Theseus.Model.Duties;
using Theseus.Model.Links;
using Theseus.Model.Proposals;
using Theseus.Model.Stopping;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// What the shell does today for start, stop, close, a duty's tick and a proposal's approval, pinned as it is, quirks
/// included, so that moving each feature out of the shell cannot change it unnoticed. Built over temporary folders and
/// fakes; nothing here opens a window, starts a process or reaches this machine's own data.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public sealed class ShellCharacterisationTests
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private const string SessionA = "a1b2c3d4-0000-4000-8000-000000000001";
    private ShellFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new ShellFixture(Nine);

    [TearDown]
    public void TearDown() => _fixture.Dispose();

    [Test]
    public void TheShell_IsBuiltOverTheFoldersGiven_AndRefreshesWithNothingOnTheBoard()
    {
        _fixture.Shell.Refresh();

        Assert.Multiple(() =>
        {
            Assert.That(_fixture.Shell.DataFolder, Is.EqualTo(_fixture.Folders.Data));
            Assert.That(_fixture.Shell.Board.Cards, Is.Empty);
        });
    }

    [Test]
    public void Start_OpensOneTerminalTab_RecordsTheRun_AndSaysSo()
    {
        _fixture.Card("alpha");
        _fixture.Shell.Refresh();
        WorkstreamCardViewModel card = _fixture.Shell.Board.Card("alpha")!;

        _fixture.Shell.StartCardCommand.Execute(card);

        Assert.Multiple(() =>
        {
            Assert.That(_fixture.Processes.Started.Select(start => start.ExecutablePath), Is.EqualTo(new[] { @"C:\terminal\wt.exe" }));
            Assert.That(_fixture.Runs.Select(run => (run.WorkstreamKey, run.ClaudeSessionId)),
                Is.EqualTo(new[] { ("alpha", "00000000-0000-0000-0000-000000000001") }));
            Assert.That(_fixture.Shell.Notice, Is.EqualTo("Started Card alpha."));
        });
    }

    [Test]
    public void Stop_OfABusySession_LeavesAStopRequestForItsNextTurn_AndSaysSo()
    {
        _fixture.InstallHook();
        _fixture.Card("alpha", lastSessionId: SessionA);
        _fixture.Live(SessionA, "busy", Nine.AddMinutes(-10));
        _fixture.Shell.Refresh();
        WorkstreamCardViewModel card = _fixture.Shell.Board.Card("alpha")!;

        _fixture.Shell.StopCardCommand.Execute(card);

        PendingStopRequest? waiting = _fixture.Stores.StopRequests.Waiting(SessionA);
        Assert.Multiple(() =>
        {
            Assert.That(waiting?.WorkstreamKey, Is.EqualTo("alpha"));
            Assert.That(waiting?.ExpiresUtc, Is.EqualTo(Nine.AddHours(4)));
            Assert.That(_fixture.Processes.Started, Is.Empty);
            Assert.That(_fixture.Shell.Notice, Is.EqualTo("One session will be asked to write its handoff and exit when its turn ends."));
        });
    }

    [Test]
    public void Close_OfASessionThatHandedOver_TypesNothingWhenItsTabCannotBeFound_AndKeepsTheRequest()
    {
        _fixture.InstallHook();
        string work = _fixture.Card("alpha", lastSessionId: SessionA);
        _fixture.Live(SessionA, "idle", Nine.AddMinutes(-30));
        _fixture.Shell.Refresh();
        _fixture.Shell.StopCardCommand.Execute(_fixture.Shell.Board.Card("alpha")!);
        PendingStopRequest asked = _fixture.Stores.StopRequests.Waiting(SessionA)!;
        _fixture.Stores.StopRequests.Claim(SessionA, Nine.AddMinutes(1));
        Assert.That(asked.HandoffPath, Does.StartWith(work), "the close step reads the handoff the stop named");
        File.WriteAllText(asked.HandoffPath!, "Handed over.");
        File.SetLastWriteTimeUtc(asked.HandoffPath!, Nine.AddMinutes(2).UtcDateTime);
        _fixture.Clock.UtcNow = Nine.AddMinutes(10);

        _fixture.Shell.Refresh();

        Assert.Multiple(() =>
        {
            Assert.That(_fixture.Stores.StopRequests.Delivered(SessionA), Is.Not.Null, "nothing was typed, so the request stays");
            Assert.That(_fixture.Stores.CardEvents.For("alpha").Select(each => each.Text), Is.Empty);
            Assert.That(_fixture.Shell.Board.Card("alpha")!.StopReason?.Kind.ToString(), Is.Null, "a handed-over session whose tab cannot be found shows no stop reason");
        });
    }

    [Test]
    public void ADutyTick_StartsTheIdleCardItIsDueOn_AndRecordsIt()
    {
        _fixture.Card("alpha");
        _fixture.Shell.Refresh();
        DutyBook book = new(new DutyStore(Path.Combine(_fixture.Folders.Data, "duties.json")), _fixture.Clock, TimeZoneInfo.Utc);
        book.Set("alpha", "Check in", "Say how it went.", DutyCadence.Every(TimeSpan.FromMinutes(5)), DutyEnd.Never, null);
        _fixture.Shell.Duties = book;
        _fixture.Clock.UtcNow = Nine.AddMinutes(6);

        _fixture.Shell.TickDuties();

        Assert.Multiple(() =>
        {
            Assert.That(_fixture.Processes.Started, Has.Count.EqualTo(1));
            Assert.That(book.Find("alpha", "Check in")!.State?.NextDueUtc, Is.EqualTo(Nine.AddMinutes(10)),
                "the next run keeps to the cadence from when the duty was set, not from the late run");
            Assert.That(_fixture.Stores.CardEvents.For("alpha").Select(each => each.Text), Is.EqualTo(new[] { "Duty \"Check in\" run 1 given: started" }));
        });
    }

    [Test]
    public void Approving_AProposal_MakesItsCard_LinksItToTheProposer_AndStartsNothing()
    {
        _fixture.Card("lead");
        _fixture.Shell.Refresh();
        LinkBook links = new(new LinkStateStore(Path.Combine(_fixture.Folders.Data, "links.json")), _fixture.Clock);
        ChainsViewModel chains = new(links, () => [.. _fixture.Shell.Board.Cards], () => "briefs", _fixture.Shell.Refresh, _ => { });
        _fixture.Shell.Chains = chains;
        ProposalBook proposals = new(new ProposalStateStore(Path.Combine(_fixture.Folders.Data, "proposals.json")), _fixture.Clock);
        chains.Proposals = new ProposalsViewModel(proposals, () => [.. _fixture.Shell.Board.Cards], _fixture.Shell.ReviewProposal);
        string brief = Path.Combine(_fixture.Folders.Data, "BRIEF.md");
        File.WriteAllText(brief, "Do the thing.");
        WorkstreamProposal proposal = proposals.Propose("lead", "lead-session",
            new ProposalRequest("Follow on", brief, false, null, "Done.", [], null), new ProposalCheckResult(null, [])).Proposal!;

        ProposalApproval made = _fixture.Shell.ApproveFromSession(proposal, startNow: false);

        Assert.Multiple(() =>
        {
            Assert.That(made.Refusal, Is.Null);
            Assert.That(made.Key, Is.EqualTo("follow-on"));
            Assert.That(proposals.Find(proposal.Id)!.Status, Is.EqualTo(ProposalStatus.Approved));
            Assert.That(links.All.Select(link => (link.From, link.To, link.Kind.ToString())), Is.EqualTo(new[] { ("lead", "follow-on", "HandsOver") }));
            Assert.That(_fixture.Processes.Started, Is.Empty);
            Assert.That(_fixture.Shell.Notice, Is.EqualTo("Created Follow on in Today."));
        });
    }

    [Test]
    public void Rebuild_TouchesNoStore_AndPostsNothing()
    {
        _fixture.Card("alpha");
        _fixture.Card("beta");
        _fixture.Shell.Refresh();
        _fixture.ResetCounts();
        int posted = _fixture.Dispatcher.Waiting;

        _fixture.Shell.Rebuild();

        Assert.Multiple(() =>
        {
            Assert.That(_fixture.StoreCalls, Is.Zero);
            Assert.That(_fixture.Dispatcher.Waiting, Is.EqualTo(posted));
        });
    }

    [Test]
    public void TheRefresh_RunsTodaysStepsInTodaysOrder_EachOwnedByOneFeature()
    {
        Assert.That(_fixture.Shell.Reconcile.Steps.Select(step => $"{step.Name}: {step.Feature}"), Is.EqualTo(new[]
        {
            "board: Board", "lanes: Board", "sessions: Sessions", "lifecycles: Sessions", "projects: Projects", "snapshot: Board",
            "regroup: Board", "pull requests: Workstreams", "adoption: Sessions", "stops: Sessions", "account: Frame",
            "sweeps: Sessions", "drawer: Workstreams", "duties: Duties", "waiting: Board",
        }));
    }

    [Test]
    public void TheProjectsStep_ReadsOffTheWindowsThread_AsTheOtherReadingStepsDo()
    {
        Assert.That(_fixture.Shell.Reconcile.Steps.OfType<IReadingStep>().Select(step => step.Name),
            Is.EqualTo(new[] { "board", "sessions", "lifecycles", "projects", "snapshot", "pull requests" }));
    }
}
