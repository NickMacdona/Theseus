using System.Windows.Threading;
using Theseus.App.Features.Lineage;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Colour;
using Theseus.Core.Domain;
using Theseus.Core.Lineage;
using Theseus.Core.Mailbox;
using Theseus.Core.Refresh;
using Theseus.Tests.Features;
using Theseus.Tests.Views;

namespace Theseus.Tests.Lineage;

/// <summary>The board's side of lineage: making and starting a fork's card through the real board, and what a refresh shows.</summary>
[TestFixture]
[NonParallelizable]
public class LineageBoardTests
{
    private const string Parent = "parent-card";
    private const string Minted = "f0f0f0f0-1111-4222-8333-444455556666";

    [Test]
    public async Task CreateCardAsync_MakesTheCardInTheParentsLaneAreaAndDirectoriesUnderAKeyOfItsOwn()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        (BoardSplitHost host, Workstream parent, _) = Open(fixture, new RecordingLauncher(fixture));

        Workstream child = await host.CreateCardAsync(new ForkCardRequest(parent, "Parent card", "You own the importer."), CancellationToken.None);
        SessionPlan plan = fixture.Registry.Service<IPlanStore>().TryRead(child.Key)!;

        Assert.Multiple(() =>
        {
            Assert.That(child.Key, Is.EqualTo("parent-card-2"), "a title already taken still gets a key of its own");
            Assert.That((child.Column, child.Area), Is.EqualTo((parent.Column, parent.Area)));
            Assert.That((parent.Column, parent.Area), Is.EqualTo(("Doing", (string?)"Work")));
            Assert.That((child.WorkingDirectory, child.AddDirectories), Is.EqualTo((parent.WorkingDirectory, parent.AddDirectories)));
            Assert.That(parent.AddDirectories, Is.EqualTo(new[] { Path.Combine(fixture.Root, "shared") }));
            Assert.That((plan.Title, plan.Prompt, plan.ResumeSessionId), Is.EqualTo(("Parent card", "You own the importer.", (string?)null)));
            Assert.That(plan.Color, Is.Not.EqualTo("#208DD7").And.Not.Empty, "the fork gets a colour of its own");
            Assert.That(WpfHost.Run(() => fixture.Board.Card(child.Key)), Is.Not.Null);
        });
    }

    [Test]
    public async Task StartForkAsync_LaunchesOnTheUiThreadAndRemembersTheMintedSessionOnTheCardAndItsPlan()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        RecordingLauncher launcher = new(fixture);
        (BoardSplitHost host, Workstream parent, _) = Open(fixture, launcher);
        Workstream child = await host.CreateCardAsync(new ForkCardRequest(parent, "Importer fork", "You own the importer."), CancellationToken.None);

        ForkStart start = await host.StartForkAsync(child, LineageBed.ParentSession, CancellationToken.None);
        string? none = await host.FailureOfAsync(start, CancellationToken.None);

        IRunLog runs = fixture.Registry.Service<IRunLog>();
        SessionRun run = runs.Read().Single();
        runs.AppendEnd(new RunEnd(run.Id, null, null, SessionExitReason.NeverStarted));
        string? failure = await host.FailureOfAsync(start, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((start.SessionId, start.LaunchId, start.Refusal), Is.EqualTo(((string?)Minted, (string?)run.Id.ToString("N"), (string?)null)));
            Assert.That(launcher.Calls.Single(), Is.EqualTo(("importer-fork", fixture.Registry.Service<IPlanStore>().PathFor("importer-fork"),
                LineageBed.ParentSession, "WPF test host")));
            Assert.That(WpfHost.Run(() => fixture.Board.Card("importer-fork")!.Workstream.LastSessionId), Is.EqualTo(Minted));
            Assert.That(fixture.Registry.Service<IPlanStore>().TryRead("importer-fork")!.ResumeSessionId, Is.EqualTo(Minted));
            Assert.That(none, Is.Null);
            Assert.That(failure, Does.Contain("no session ever started").And.Contain(LineageBed.ParentSession));
        });
    }

    [Test]
    public async Task StartForkAsync_PreparesTheCardFirstAndLaunchesNothingWhenThatRefuses()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        RecordingLauncher launcher = new(fixture) { PreparationRefusal = "Importer fork did not start: its worktree is on another branch." };
        (BoardSplitHost host, Workstream parent, _) = Open(fixture, launcher);
        Workstream child = await host.CreateCardAsync(new ForkCardRequest(parent, "Importer fork", "You own the importer."), CancellationToken.None);

        ForkStart start = await host.StartForkAsync(child, LineageBed.ParentSession, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(launcher.Prepared, Is.EqualTo(new[] { "importer-fork" }));
            Assert.That(launcher.Calls, Is.Empty);
            Assert.That((start.SessionId, start.Refusal),
                Is.EqualTo(((string?)null, (string?)"Importer fork did not start: its worktree is on another branch.")));
        });
    }

    [Test]
    public async Task FailureOfAsync_GivesTheLaunchersOwnWordsWhenTheRunLogKeptThem()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        (BoardSplitHost host, Workstream parent, _) = Open(fixture, new RecordingLauncher(fixture));
        Workstream child = await host.CreateCardAsync(new ForkCardRequest(parent, "Importer fork", "You own the importer."), CancellationToken.None);
        ForkStart start = await host.StartForkAsync(child, LineageBed.ParentSession, CancellationToken.None);
        IRunLog runs = fixture.Registry.Service<IRunLog>();

        runs.AppendEnd(new RunEnd(runs.Read().Single().Id, DateTimeOffset.UtcNow, null, SessionExitReason.NeverStarted)
        {
            Failure = "The fork exited at once: no conversation found to fork.",
        });

        Assert.That(await host.FailureOfAsync(start, CancellationToken.None),
            Is.EqualTo("Its launch failed: The fork exited at once: no conversation found to fork."));
    }

    [Test]
    public async Task StartForkAsync_ReportsARefusedLaunchAndLeavesTheCardWithoutASession()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        (BoardSplitHost host, Workstream parent, _) = Open(fixture, new CoordinatorForkLauncher(fixture.Launcher));
        Workstream child = await host.CreateCardAsync(new ForkCardRequest(parent, "Importer fork", "You own the importer."), CancellationToken.None);

        ForkStart start = await host.StartForkAsync(child, LineageBed.ParentSession, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(start.SessionId, Is.Null);
            Assert.That(start.Refusal, Is.EqualTo(ShellFixture.NoClaude.Failure));
            Assert.That(host.Impediment, Is.EqualTo(ShellFixture.NoClaude.Failure), "the locator's own account of where it looked");
            Assert.That(WpfHost.Run(() => fixture.Board.Card("importer-fork")!.Workstream.LastSessionId), Is.Null);
        });
    }

    [Test]
    public async Task AddTo_OffersALauncherThatRefusesEveryForkWhenTheCoordinatorWasNotHandedOver()
    {
        await using ShellFixture fixture = WpfHost.Run(() => new ShellFixture());
        IForkLauncher launcher = fixture.Registry.Service<IForkLauncher>();

        Assert.Multiple(() =>
        {
            Assert.That(launcher, Is.InstanceOf<MissingForkLauncher>());
            Assert.That(launcher.Impediment, Is.EqualTo(MissingForkLauncher.Reason));
            Assert.That(launcher.LaunchFork(LineageBed.Card("fork", "Fork"), null, LineageBed.ParentSession),
                Is.EqualTo(new ForkLaunch(null, MissingForkLauncher.Reason)));
        });
    }

    [Test]
    public async Task GatherAsync_ShowsWhatEachCardWasForkedFromHowManyForksItHasAndTellsForksOfNewCheckpoints()
    {
        using LineageBed bed = new();
        (LineageParticipant participant, LineagePanelViewModel panel, _) = Views(bed);
        DateTimeOffset forked = bed.Now.AddHours(-1);

        await bed.ForkAsync(Parent, "Parent card with a long title to shorten", "fork-a", "Fork A", forked);
        await bed.ForkAsync(Parent, "Parent card with a long title to shorten", "fork-b", "Fork B", forked, state: ForkState.Failed);
        await bed.CheckpointAsync(Parent, "cp-1", "Design settled", forked.AddMinutes(30));

        BoardSnapshot snapshot = new(
        [
            LineageBed.Card(Parent, "Parent card renamed since", LineageBed.ParentSession),
            LineageBed.Card("fork-a", "Fork A", "a1a1a1a1-1111-4222-8333-444455556666"),
            LineageBed.Card("fork-b", "Fork B"),
            LineageBed.Card("plain", "Plain card"),
        ], [], bed.Now);

        Surface first = new();
        Surface second = new();
        (await participant.GatherAsync(snapshot, CancellationToken.None))(first);
        (await participant.GatherAsync(snapshot, CancellationToken.None))(second);

        Assert.Multiple(() =>
        {
            Assert.That(first.Badge("fork-a", LineageParticipant.ForkOfSlot)!.Text, Is.EqualTo("fork of Parent card renamed since"));
            Assert.That(first.Badge(Parent, LineageParticipant.ForksSlot)!.Text, Is.EqualTo("2 forks"));
            Assert.That(first.Badge("fork-b", LineageParticipant.ForkOfSlot), Is.EqualTo(new LineageBadge("fork failed",
                "The fork of Parent card renamed since did not start.", true)));
            Assert.That(first.Cleared, Does.Contain(("plain", LineageParticipant.ForkOfSlot)).And.Contain(("plain", LineageParticipant.ForksSlot)));
            Assert.That(second.Facets, Is.EqualTo(first.Facets), "an unchanged badge is equal, so the card is not redrawn");
            Assert.That(panel.Nodes.Cast<LineageNodeRow>().Select(row => (row.Key, row.Node.Depth)),
                Is.EqualTo(new[] { (Parent, 0), ("fork-a", 1), ("fork-b", 1) }));
            Assert.That(panel.Summary, Is.EqualTo("1 card split into 2 forks."));
            Assert.That(bed.Pending("fork-a"), Has.Count.EqualTo(1), "told once across both refreshes");
            Assert.That(bed.Pending("fork-b"), Is.Empty);
            Assert.That(bed.Book.Lineage(Parent).Title, Is.EqualTo("Parent card renamed since"));
        });
    }

    [Test]
    public async Task Section_RecordsACheckpointAsksForATidyAndRunsASplitForTheCardOnShow()
    {
        using LineageBed bed = new();
        (_, _, LineageSectionViewModel section) = Views(bed);
        bed.Book.SetCards([LineageBed.Card(Parent, "Parent card", LineageBed.ParentSession)]);
        bed.Book.SetGauge(new SessionGauge(LineageBed.ParentSession, 3, 43_300, null, 10));

        WpfHost.Run(() => section.ShowCard(Parent));
        WpfHost.Run(() => section.CheckpointName = "Design settled");
        await WpfHost.Run(section.RecordCheckpointAsync);

        string afterRecord = section.Message;
        CheckpointRow row = (CheckpointRow)section.Checkpoints.Single();

        await WpfHost.Run(section.AskForTidyAsync);
        string afterTidy = section.Message;

        await WpfHost.Run(section.OpenSplitAsync);
        bool formOpen = section.IsSplitting;
        List<string> notes = [.. section.SplitNotes];

        WpfHost.Run(() =>
        {
            section.SplitRows[0].Title = "Importer fork";
            section.SplitRows[0].Role = "You own the importer.";
            section.SplitRows.RemoveAt(1);
        });
        await WpfHost.Run(section.StartSplitAsync);
        WpfHost.Run(WpfHost.Pump);

        Assert.Multiple(() =>
        {
            Assert.That(section.Summary, Is.EqualTo("Context: 43.3k tokens, 3 turns seen"));
            Assert.That(afterRecord, Is.EqualTo("Recorded checkpoint \"Design settled\" at 3 turns."));
            Assert.That((row.Name, row.Detail), Is.EqualTo(("Design settled", "2030-01-02 09:00 UTC, recorded by you, 3 turns, 43.3k tokens")));
            Assert.That(section.CheckpointName, Is.Empty);
            Assert.That(afterTidy, Does.StartWith("Asked."));
            Assert.That(bed.Mailbox.Pending(Parent).Single().Text, Is.EqualTo(LineageText.TidyFact));
            Assert.That(formOpen, Is.True);
            Assert.That(notes, Does.Contain(SplitService.NoLiveSessionNote));
            Assert.That(section.IsSplitting, Is.False);
            Assert.That(section.SplitResults.Single(), Does.StartWith("Importer fork: failed. "));
            Assert.That(section.Error, Is.EqualTo("0 of 1 forks started. Each card that did not is marked with the reason."));
            Assert.That(section.Children.Cast<RelationRow>().Single().Detail, Does.Contain(QuietHost.Reason));
        });
    }

    [Test]
    public void Selected_OpensTheCardOfANodeThatIsStillOnTheBoardAndNotOneThatHasGone()
    {
        List<string> opened = [];
        LineagePanelViewModel panel = new(opened.Add);

        panel.Show(
        [
            new LineageNode("parent-card", "Parent card", 0, "idle", false, string.Empty, string.Empty, null),
            new LineageNode("fork-gone", "Deleted fork", 1, LineageTree.Gone, true, string.Empty, string.Empty, null),
        ]);
        object first = panel.Nodes[0];

        panel.Selected = panel.Nodes[1];
        panel.Selected = panel.Nodes[0];
        panel.Show(
        [
            new LineageNode("parent-card", "Parent card", 0, "idle", false, string.Empty, string.Empty, null),
            new LineageNode("fork-gone", "Deleted fork", 1, LineageTree.Gone, true, string.Empty, string.Empty, null),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(opened, Is.EqualTo(new[] { "parent-card" }));
            Assert.That(panel.Nodes[0], Is.SameAs(first), "an unchanged node keeps the row on screen");
        });
    }

    private static (BoardSplitHost Host, Workstream Parent, Dispatcher Ui) Open(ShellFixture fixture, IForkLauncher launcher)
    {
        IPlanStore plans = fixture.Registry.Service<IPlanStore>();

        plans.Write(Parent, new SessionPlan(1, "Parent card", "#208DD7", fixture.Root, [Path.Combine(fixture.Root, "shared")],
            LineageBed.ParentSession, DateTimeOffset.UnixEpoch.ToString("O"), "Carry on."));

        return WpfHost.Run(() =>
        {
            fixture.Shell.Refresh();
            fixture.Board.Place(Parent, "Doing", "Work");

            Dispatcher ui = Dispatcher.CurrentDispatcher;
            BoardSplitHost host = new(launcher, plans, fixture.Registry.Service<IRunLog>(), fixture.Board, fixture.Shell,
                new TabColourAllocator(), ui, fixture.Registry.Service<ISystemClock>());

            return (host, fixture.Board.Card(Parent)!.Workstream, ui);
        });
    }

    private static (LineageParticipant Participant, LineagePanelViewModel Panel, LineageSectionViewModel Section) Views(LineageBed bed)
    {
        SplitService split = new(new QuietHost(), bed.Store, bed.Book, new SessionsSeen(Path.Combine(bed.Root, "sessions-seen")),
            _ => true, () => bed.Now, TimeSpan.FromSeconds(5));
        LineagePanelViewModel panel = new(_ => { });
        LineageSectionViewModel section = new(bed.Service, split, bed.Book, new NoRefresh(), () => [], _ => { });

        return (new LineageParticipant(bed.Store, bed.Book, bed.Service, panel, section), panel, section);
    }

    /// <summary>Starts nothing, the way the coordinator does on a machine with no terminal, and records the run it would have.</summary>
    private sealed class RecordingLauncher(ShellFixture fixture) : IForkLauncher
    {
        public List<(string CardKey, string? PlanPath, string ParentSessionId, string? Thread)> Calls { get; } = [];

        public string? Impediment => null;

        public List<string> Prepared { get; } = [];

        public string? PreparationRefusal { get; set; }

        public Task<string?> PrepareAsync(Workstream card, CancellationToken cancellationToken)
        {
            Prepared.Add(card.Key);

            return Task.FromResult(PreparationRefusal);
        }

        public ForkLaunch LaunchFork(Workstream card, string? planPath, string parentSessionId)
        {
            Calls.Add((card.Key, planPath, parentSessionId, Thread.CurrentThread.Name));
            fixture.Registry.Service<IRunLog>().Append(new SessionRun(Guid.NewGuid(), Minted, card.Key, card.WorkingDirectory, null,
                SessionLaunchMode.FirstRun, card.Prompt, card.Title, card.ColorHex, DateTimeOffset.UtcNow, null, null, null, null,
                SessionExitReason.Unknown)
            {
                ForkedFromSessionId = parentSessionId,
            });

            return new ForkLaunch(Minted, null);
        }
    }

    /// <summary>Makes a card in memory and refuses every launch.</summary>
    internal sealed class QuietHost : ISplitHost
    {
        public const string Reason = "This test starts no session.";

        public string? Impediment => null;

        public Task<Workstream> CreateCardAsync(ForkCardRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(LineageBed.Card(WorkstreamKey.FromTitle(request.Title), request.Title));

        public Task<ForkStart> StartForkAsync(Workstream child, string parentSessionId, CancellationToken cancellationToken) =>
            Task.FromResult(ForkStart.Refused(Reason));

        public Task<string?> FailureOfAsync(ForkStart start, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    internal sealed class NoRefresh : IRefreshRequests
    {
        public void Request(string reason)
        {
        }
    }

    private sealed class Surface : IBoardSurface
    {
        public Dictionary<(string Card, string Slot), CardFacet> Facets { get; } = [];

        public List<(string Card, string Slot)> Cleared { get; } = [];

        public LineageBadge? Badge(string cardKey, string slot) =>
            Facets.TryGetValue((cardKey, slot), out CardFacet? facet) ? (LineageBadge)facet.ViewModel : null;

        public void SetFacet(string cardKey, CardFacet facet) => Facets[(cardKey, facet.Slot)] = facet;

        public void ClearFacet(string cardKey, string slot) => Cleared.Add((cardKey, slot));

        public void Notice(string text) => Assert.Fail(text);
    }
}
