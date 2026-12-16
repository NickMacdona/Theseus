using System.Text.Json.Nodes;
using Theseus.App.Features;
using Theseus.App.Features.Inbox;
using Theseus.App.Features.Proposals;
using Theseus.Core.Abstractions;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Features;
using Theseus.Core.Links;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Proposals;
using Theseus.Core.Refresh;
using Theseus.Tests.Features;
using Theseus.Tests.Views;

namespace Theseus.Tests.Proposals;

/// <summary>
/// Proposals over the whole shell with every module registered as the application registers them: the
/// real tools, inbox panel, card creator, links and lineage. The shell finds nothing to launch, so an
/// approval that asks for a start is the case where the start is refused.
/// </summary>
[TestFixture]
[NonParallelizable]
public class ProposalBoardTests
{
    private const string Proposer = "errors-card";
    private const string ProposerSession = "a1a1a1a1-1111-4222-8333-444455556666";
    private const string Opening = "Fix the null total in the importer. Start with the brief.";

    private ShellFixture _fixture = null!;
    private string _brief = null!;
    private List<string> _opened = null!;

    [SetUp]
    public void SetUp()
    {
        _fixture = WpfHost.Run(() => new ShellFixture());
        _fixture.Registry.Service<IPlanStore>().Write(Proposer, new SessionPlan(1, "Review the errors", "#208DD7", _fixture.Root,
            [Path.Combine(_fixture.Root, "shared")], ProposerSession, DateTimeOffset.UnixEpoch.ToString("O"), "Carry on."));
        _brief = Path.Combine(_fixture.Root, "brief.md");
        File.WriteAllText(_brief, "# The bug");
        _opened = [];

        WpfHost.Run(() =>
        {
            _fixture.RunAll();

            foreach (MessageKindInfo kind in _fixture.Registry.Contributions<MessageKindInfo>())
            {
                _fixture.Registry.Service<MessageKinds>().Register(kind);
            }

            _fixture.Shell.Refresh();
            _fixture.Board.Place(Proposer, "Doing", "Work");
        });
    }

    [TearDown]
    public async Task TearDown() => await _fixture.DisposeAsync();

    [Test]
    public async Task Gather_ShowsAWaitingProposalInTheInboxPanelAndCountsItInTheProposersBadge()
    {
        string id = await ProposeAsync(kind: "fork", issue: "ABC-123", wait: true, reportBack: "The commit.");

        (InboxPanelViewModel panel, ProposalRowViewModel row, Surface surface) = await RefreshAsync();

        Assert.Multiple(() =>
        {
            Assert.That((panel.OpenCount, panel.Summary, panel.Items.Count), Is.EqualTo((1, "1 item waiting on you", 0)));
            Assert.That(InboxModule.PanelTitle(panel.OpenCount), Is.EqualTo("Inbox (1)"));
            Assert.That(surface.Badges[Proposer], Is.EqualTo(new InboxBadge(1)));
            Assert.That((row.Id, row.CardKey, row.CardTitle, row.Title), Is.EqualTo((id, Proposer, "Review the errors", "Fix the null total")));
            Assert.That((row.IsFork, row.Issue, row.Opening, row.Brief, row.ReportBack, row.WaitForIt, row.StartNow),
                Is.EqualTo((true, "ABC-123", Opening, _brief, "The commit.", true, true)));
            Assert.That(row.DoneCriteria, Is.EqualTo(new[] { "The importer test passes." }));
            Assert.That((row.Stage, row.Area), Is.EqualTo(("Doing", "Work")), "the proposer's own lane and area are the default");
            Assert.That(row.Stages, Is.EqualTo(new[] { "New", "Doing" }));
        });
    }

    [Test]
    public async Task Gather_KeepsWhatTheOwnerChangedOnARowAcrossARefresh()
    {
        await ProposeAsync();
        (_, ProposalRowViewModel row, _) = await RefreshAsync();

        WpfHost.Run(() =>
        {
            row.Title = "Importer total";
            row.Stage = "New";
            row.StartNow = false;
        });
        (_, ProposalRowViewModel again, _) = await RefreshAsync();

        Assert.Multiple(() =>
        {
            Assert.That(again, Is.SameAs(row));
            Assert.That((again.Title, again.Stage, again.StartNow), Is.EqualTo(("Importer total", "New", false)));
        });
    }

    [Test]
    public async Task Approve_MakesExactlyOneCardThroughTheSharedCreatorWithTheProposersDirectoriesTheIssueAndTheOpening()
    {
        string id = await ProposeAsync(issue: "ABC-123");
        (InboxPanelViewModel panel, ProposalRowViewModel row, _) = await RefreshAsync();
        IPlanStore plans = _fixture.Registry.Service<IPlanStore>();

        WpfHost.Run(() =>
        {
            row.Stage = "New";
            row.StartNow = false;
        });
        await WpfHost.Run(() => row.ApproveCommand.ExecuteAsync(null));

        SessionPlan plan = plans.TryRead("fix-the-null-total")!;
        Workstream made = WpfHost.Run(() => _fixture.Board.Card("fix-the-null-total")!.Workstream);
        CardProposals proposer = await Store().ReadAsync(Proposer, CancellationToken.None);
        CardProposals madeRecord = await Store().ReadAsync("fix-the-null-total", CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(row.Failure, Is.Empty);
            Assert.That(plans.Keys(), Is.EquivalentTo(new[] { Proposer, "fix-the-null-total" }));
            Assert.That((plan.Title, plan.Cwd, plan.Prompt, plan.ResumeSessionId), Is.EqualTo(("Fix the null total", _fixture.Root, Opening, (string?)null)));
            Assert.That(plan.AddDirs, Is.EqualTo(new[] { Path.Combine(_fixture.Root, "shared") }));
            Assert.That((made.Column, made.Area, made.LastSessionId), Is.EqualTo(("New", (string?)"Work", (string?)null)));
            Assert.That(made.JiraKeys, Is.EqualTo(new[] { "ABC-123" }));
            Assert.That(proposer.Proposals.Single(), Has.Property(nameof(Proposal.State)).EqualTo(ProposalState.Approved)
                .And.Property(nameof(Proposal.MadeCardKey)).EqualTo("fix-the-null-total"));
            Assert.That((madeRecord.Origin!.ProposerKey, madeRecord.Origin.ProposalId, madeRecord.Origin.Depth), Is.EqualTo((Proposer, id, 1)));
            Assert.That(panel.OpenCount, Is.Zero, "the row leaves the panel once the proposal is decided");
        });
    }

    [Test]
    public async Task Approve_TellsTheProposerWhichCardItsProposalBecame()
    {
        string id = await ProposeAsync();
        (_, ProposalRowViewModel row, _) = await RefreshAsync();

        WpfHost.Run(() => row.StartNow = false);
        await WpfHost.Run(() => row.ApproveCommand.ExecuteAsync(null));
        SessionMessage message = _fixture.Mailbox.Pending(Proposer).Single();

        Assert.That((message.Kind, message.Urgency, message.Text), Is.EqualTo((ProposalText.ApprovedKind, MessageUrgency.Normal,
            $"Proposal {id} (\"Fix the null total\") was approved: it is now card \"Fix the null total\" (fix-the-null-total).")));
    }

    [Test]
    public async Task Approve_LinksTheProposerAsBlockedByTheNewCardWhenAskedTo()
    {
        await ProposeAsync(wait: true);
        (_, ProposalRowViewModel row, _) = await RefreshAsync();

        WpfHost.Run(() => row.StartNow = false);
        await WpfHost.Run(() => row.ApproveCommand.ExecuteAsync(null));
        BlockLink link = (await _fixture.Registry.Service<LinkBook>().SnapshotAsync(CancellationToken.None)).Links.Single().Link;

        Assert.That((link.Card, link.Blocker.Kind, link.Blocker.Target, link.State, link.MadeBySession),
            Is.EqualTo((Proposer, BlockerKind.Card, "fix-the-null-total", LinkState.Open, (string?)ProposerSession)));
    }

    [Test]
    public async Task Approve_MakesNoLinkWhenTheProposalDidNotAskToWait()
    {
        await ProposeAsync();
        (_, ProposalRowViewModel row, _) = await RefreshAsync();

        WpfHost.Run(() => row.StartNow = false);
        await WpfHost.Run(() => row.ApproveCommand.ExecuteAsync(null));

        Assert.That((await _fixture.Registry.Service<LinkBook>().SnapshotAsync(CancellationToken.None)).Links, Is.Empty);
    }

    [Test]
    public async Task Approve_KeepsTheCardUnstartedAndTellsTheOwnerWhyWhenAFreshStartIsRefused()
    {
        await ProposeAsync();
        (_, ProposalRowViewModel row, _) = await RefreshAsync();

        await WpfHost.Run(() => row.ApproveCommand.ExecuteAsync(null));
        Proposal stored = (await Store().ReadAsync(Proposer, CancellationToken.None)).Proposals.Single();
        string said = $"Card \"Fix the null total\" (fix-the-null-total) was made. It was not started. {ShellFixture.NoClaude.Failure}";

        Assert.Multiple(() =>
        {
            Assert.That(WpfHost.Run(() => _fixture.Shell.Notice), Is.EqualTo(said));
            Assert.That((stored.State, stored.StartProblem), Is.EqualTo((ProposalState.Approved, (string?)said)));
            Assert.That(WpfHost.Run(() => _fixture.Board.Card("fix-the-null-total")!.Workstream.LastSessionId), Is.Null);
        });
    }

    [Test]
    public async Task Approve_KeepsTheCardUnstartedAndTellsTheOwnerWhyWhenTheLineageForkIsRefused()
    {
        await ProposeAsync(kind: "fork");
        (_, ProposalRowViewModel row, _) = await RefreshAsync();

        await WpfHost.Run(() => row.ApproveCommand.ExecuteAsync(null));
        Proposal stored = (await Store().ReadAsync(Proposer, CancellationToken.None)).Proposals.Single();

        Assert.Multiple(() =>
        {
            Assert.That(stored.State, Is.EqualTo(ProposalState.Approved));
            Assert.That(stored.StartProblem, Does.StartWith(
                "Card \"Fix the null total\" (fix-the-null-total) was made. Its fork of \"Review the errors\" was not started. "));
            Assert.That(WpfHost.Run(() => _fixture.Shell.Notice), Is.EqualTo(stored.StartProblem));
            Assert.That(WpfHost.Run(() => _fixture.Board.Card("fix-the-null-total")), Is.Not.Null);
        });
    }

    [Test]
    public async Task Reject_TellsTheProposerWithTheOwnersNoteAndMakesNoCard()
    {
        string id = await ProposeAsync();
        (InboxPanelViewModel panel, ProposalRowViewModel row, _) = await RefreshAsync();

        WpfHost.Run(() => row.Note = "Already fixed.");
        await WpfHost.Run(() => row.RejectCommand.ExecuteAsync(null));
        SessionMessage message = _fixture.Mailbox.Pending(Proposer).Single();

        Assert.Multiple(() =>
        {
            Assert.That((message.Kind, message.Text), Is.EqualTo((ProposalText.RejectedKind,
                $"Proposal {id} (\"Fix the null total\") was rejected. Note: Already fixed.")));
            Assert.That(_fixture.Registry.Service<IPlanStore>().Keys(), Is.EqualTo(new[] { Proposer }));
            Assert.That(panel.OpenCount, Is.Zero);
        });
    }

    [Test]
    public async Task OpenBrief_OpensTheBriefsFile()
    {
        await ProposeAsync();
        ProposalRowViewModel row = new((await Store().WaitingAsync(CancellationToken.None)).Single(), new NoOwner(), new NoRefresh(),
            new ProposalRowActions(_opened.Add, _ => { }, _ => { }, _ => { }));

        row.Update((await Store().WaitingAsync(CancellationToken.None)).Single(), "Review the errors", "Doing", "Work", ["Doing"], ["Work"],
            DateTimeOffset.UtcNow);
        await row.OpenBriefCommand.ExecuteAsync(null);

        Assert.That(_opened, Is.EqualTo(new[] { _brief }));
    }

    [Test]
    public async Task Section_ShowsOnTheNewCardWhoProposedItWithTheCriteriaAndTheBrief()
    {
        await ProposeAsync(reportBack: "The commit.");
        await ApproveWithoutStartingAsync();

        ProposalsSectionViewModel section = await ShowAsync("fix-the-null-total");

        Assert.Multiple(() =>
        {
            Assert.That(section.Origin, Is.EqualTo(new ProposalOriginView("Proposed by \"Review the errors\" (errors-card) as a fresh card",
                Proposer, section.Origin!.DoneCriteria, _brief, "The commit.")));
            Assert.That(section.Origin!.DoneCriteria, Is.EqualTo(new[] { "The importer test passes." }));
            Assert.That((section.HasOrigin, section.HasProposals, section.IsEmpty), Is.EqualTo((true, false, false)));
        });
    }

    [Test]
    public async Task Section_ShowsOnTheProposerItsProposalsWithWhatBecameOfEachAndWhetherAReportCameBack()
    {
        string approved = await ProposeAsync();
        await ApproveWithoutStartingAsync();
        string waiting = await ProposeAsync(title: "Check the exporter");
        await CallAsync("report_back", new JsonObject { ["text"] = "Fixed in the importer." }, "fix-the-null-total", "Fix the null total");

        ProposalsSectionViewModel section = await ShowAsync(Proposer);

        Assert.That(section.Proposals.Cast<ProposalDrawerItem>(), Is.EqualTo(new[]
        {
            new ProposalDrawerItem(approved, "\"Fix the null total\" (fresh, approved)",
                "Became card \"Fix the null total\" (fix-the-null-total).", "Report: Fixed in the importer.", "fix-the-null-total"),
            new ProposalDrawerItem(waiting, "\"Check the exporter\" (fresh, waiting)", "Waiting for you in the Inbox.", string.Empty, null),
        }));
    }

    [Test]
    public async Task Section_SaysCardRemovedOnceTheCardAProposalBecameIsDeleted()
    {
        string id = await ProposeAsync();
        await ApproveWithoutStartingAsync();
        WpfHost.Run(() => _fixture.Board.Remove(_fixture.Board.Card("fix-the-null-total")!));

        ProposalsSectionViewModel section = await ShowAsync(Proposer);

        Assert.That(section.Proposals.Cast<ProposalDrawerItem>().Single(), Is.EqualTo(new ProposalDrawerItem(id,
            "\"Fix the null total\" (fresh, approved)", "Became card \"Fix the null total\" (fix-the-null-total): card removed.",
            "No report has come back.", null)));
    }

    [Test]
    public async Task Remove_OfTheProposerLeavesTheCardItsProposalBecameOnTheBoardWithItsOrigin()
    {
        await ProposeAsync();
        await ApproveWithoutStartingAsync();
        WpfHost.Run(() => _fixture.Board.Remove(_fixture.Board.Card(Proposer)!));

        ProposalsSectionViewModel section = await ShowAsync("fix-the-null-total");

        Assert.Multiple(() =>
        {
            Assert.That(WpfHost.Run(() => _fixture.Board.Card("fix-the-null-total")), Is.Not.Null);
            Assert.That(section.Origin!.Heading, Is.EqualTo("Proposed by \"Review the errors\" (errors-card, no longer on the board) as a fresh card"));
        });
    }

    private ProposalStore Store() => new(new CardDataStore(_fixture.Paths.CardsRoot), _fixture.Paths.CardsRoot);

    private async Task<string> ProposeAsync(string title = "Fix the null total", string kind = "fresh", string? issue = null, bool wait = false,
        string? reportBack = null)
    {
        JsonObject result = await CallAsync("propose_card", new JsonObject
        {
            ["title"] = title,
            ["opening"] = Opening,
            ["brief"] = _brief,
            ["done_criteria"] = new JsonArray("The importer test passes."),
            ["kind"] = kind,
            ["issue"] = issue,
            ["wait_for_it"] = wait,
            ["report_back"] = reportBack,
        }, Proposer, "Review the errors");

        return (string)result["id"]!;
    }

    private async Task<JsonObject> CallAsync(string tool, JsonObject arguments, string card, string title)
    {
        IMcpTool found = _fixture.Registry.Contributions<IMcpTool>().Single(candidate => candidate.Name == tool);
        JsonObject result = await found.CallAsync(new McpSession(ProposerSession, card, title), arguments, CancellationToken.None);

        Assert.That((bool?)result["isError"], Is.False, result.ToJsonString());

        return JsonNode.Parse((string)result["content"]![0]!["text"]!)!.AsObject();
    }

    private async Task ApproveWithoutStartingAsync()
    {
        (_, ProposalRowViewModel row, _) = await RefreshAsync();

        WpfHost.Run(() => row.StartNow = false);
        await WpfHost.Run(() => row.ApproveCommand.ExecuteAsync(null));

        Assert.That(row.Failure, Is.Empty);
    }

    /// <summary>Runs the inbox's refresh participant, the way a refresh does, and returns the panel with its first proposal row.</summary>
    private async Task<(InboxPanelViewModel Panel, ProposalRowViewModel Row, Surface Surface)> RefreshAsync()
    {
        IRefreshParticipant participant = _fixture.Registry.Contributions<IRefreshParticipant>().OfType<InboxParticipant>().Single();
        BoardSnapshot snapshot = WpfHost.Run(() => new BoardSnapshot(
            [.. _fixture.Board.Cards.Select(card => card.Workstream)], [], DateTimeOffset.UtcNow));
        Action<IBoardSurface> apply = await participant.GatherAsync(snapshot, CancellationToken.None);
        Surface surface = new();

        return WpfHost.Run(() =>
        {
            apply(surface);

            InboxPanelViewModel panel = _fixture.Registry.Contributions<PanelRegistration>()
                .Select(registration => registration.ViewModel).OfType<InboxPanelViewModel>().Single();

            return (panel, panel.Guests.Single().Rows.OfType<ProposalRowViewModel>().First(), surface);
        });
    }

    private async Task<ProposalsSectionViewModel> ShowAsync(string card)
    {
        ProposalsSectionViewModel section = _fixture.Registry.Contributions<DrawerSectionRegistration>()
            .Select(registration => registration.ViewModel).OfType<ProposalsSectionViewModel>().Single();

        await WpfHost.Run(() => section.ShowCardAsync(card, CancellationToken.None));

        Assert.That(section.Failure, Is.Empty);

        return section;
    }

    private sealed class Surface : IBoardSurface
    {
        public Dictionary<string, object> Badges { get; } = [];

        public void SetFacet(string cardKey, CardFacet facet)
        {
            if (facet.Slot == InboxParticipant.BadgeSlot)
            {
                Badges[cardKey] = facet.ViewModel;
            }
        }

        public void ClearFacet(string cardKey, string slot)
        {
        }

        public void Notice(string text)
        {
        }
    }

    private sealed class NoRefresh : IRefreshRequests
    {
        public void Request(string reason)
        {
        }
    }

    private sealed class NoOwner : IProposalOwner
    {
        public Task<ApprovalOutcome> ApproveAsync(string cardKey, string id, ApprovalChoices choices, CancellationToken cancellationToken) =>
            Task.FromResult(ApprovalOutcome.Refused("This test decides nothing."));

        public Task<ApprovalOutcome> RejectAsync(string cardKey, string id, string? note, CancellationToken cancellationToken) =>
            Task.FromResult(ApprovalOutcome.Refused("This test decides nothing."));
    }
}
