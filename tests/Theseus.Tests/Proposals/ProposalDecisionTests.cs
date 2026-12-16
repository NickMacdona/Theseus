using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Mailbox;
using Theseus.Core.Proposals;

namespace Theseus.Tests.Proposals;

[TestFixture]
public class ProposalDecisionTests
{
    private ProposalBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new ProposalBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task ApproveAsync_MakesOneCardWithTheProposersDirectoriesLaneAreaIssueAndOpening()
    {
        Proposal proposal = await _bed.ProposeAsync(issue: "ABC-123");

        ApprovalOutcome outcome = await ApproveAsync(proposal);
        Workstream proposer = _bed.Cards.Single(card => card.Key == ProposalBed.Proposer);

        Assert.Multiple(() =>
        {
            Assert.That((outcome.Refusal, outcome.Approved, outcome.Problems.Count), Is.EqualTo(((string?)null, true, 0)));
            Assert.That(_bed.Host.Created.Single(), Is.EqualTo(new ProposedCard("Fix the null total", proposal.Opening,
                proposer.WorkingDirectory, proposer.AddDirectories, "Doing", "Work", "ABC-123")));
            Assert.That((outcome.Proposal!.MadeCardKey, outcome.Proposal.MadeCardTitle), Is.EqualTo(((string?)"fix-the-null-total", (string?)"Fix the null total")));
        });
    }

    [Test]
    public async Task ApproveAsync_MarksTheProposalApprovedOnlyAfterTheCardExists()
    {
        Proposal proposal = await _bed.ProposeAsync();

        await ApproveAsync(proposal);

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Host.StatesAtCreation, Is.EqualTo(new[] { ProposalState.Waiting }));
            Assert.That(_bed.StoredAsync(proposal.Id).Result.State, Is.EqualTo(ProposalState.Approved));
            Assert.That(_bed.StoredAsync(proposal.Id).Result.DecidedUtc, Is.EqualTo(_bed.Clock.UtcNow));
        });
    }

    [Test]
    public async Task ApproveAsync_LeavesTheProposalWaitingAndSaysWhyWhenTheCardCannotBeMade()
    {
        Proposal proposal = await _bed.ProposeAsync();
        _bed.Host.CreateFailure = new IOException("The disk is full.");

        ApprovalOutcome outcome = await ApproveAsync(proposal);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Refusal, Is.EqualTo("The card could not be made, so the proposal is still waiting: The disk is full."));
            Assert.That(outcome.Approved, Is.False);
            Assert.That(_bed.StoredAsync(proposal.Id).Result.State, Is.EqualTo(ProposalState.Waiting));
            Assert.That(_bed.Mailbox.Pending(ProposalBed.Proposer), Is.Empty);
            Assert.That(_bed.Host.StartedFresh, Is.Empty);
        });
    }

    [Test]
    public async Task ApproveAsync_RecordsOnTheNewCardWhoProposedItAndAtWhatDepth()
    {
        Proposal proposal = await _bed.ProposeAsync(reportBack: "The commit.");

        await ApproveAsync(proposal);
        ProposalOrigin origin = (await _bed.Store.ReadAsync("fix-the-null-total", CancellationToken.None)).Origin!;

        Assert.Multiple(() =>
        {
            Assert.That((origin.ProposerKey, origin.ProposerTitle, origin.ProposalId, origin.Depth, origin.Kind),
                Is.EqualTo((ProposalBed.Proposer, ProposalBed.ProposerTitle, proposal.Id, 1, ProposalKind.Fresh)));
            Assert.That((origin.Brief, origin.ReportBack, origin.MadeUtc), Is.EqualTo((_bed.Brief, (string?)"The commit.", _bed.Clock.UtcNow)));
            Assert.That(origin.DoneCriteria, Is.EqualTo(proposal.DoneCriteria));
        });
    }

    [Test]
    public async Task ApproveAsync_UsesTheOwnersTitleKindLaneAndAreaInPlaceOfTheProposals()
    {
        Proposal proposal = await _bed.ProposeAsync(kind: "fork");

        ApprovalOutcome outcome = await _bed.Service.ApproveAsync(ProposalBed.Proposer, proposal.Id,
            new ApprovalChoices(" Importer total ", ProposalKind.Fresh, "New", "Research"), CancellationToken.None);
        ProposedCard made = _bed.Host.Created.Single();

        Assert.Multiple(() =>
        {
            Assert.That((made.Title, made.Stage, made.Area), Is.EqualTo(("Importer total", (string?)"New", (string?)"Research")));
            Assert.That(outcome.Proposal!.Kind, Is.EqualTo(ProposalKind.Fresh));
            Assert.That(_bed.Host.StartedFresh, Is.EqualTo(new[] { "importer-total" }));
            Assert.That(_bed.Host.StartedFork, Is.Empty);
        });
    }

    [Test]
    public async Task ApproveAsync_RefusesAnOwnersTitleOverEightyCharacters()
    {
        Proposal proposal = await _bed.ProposeAsync();

        ApprovalOutcome outcome = await _bed.Service.ApproveAsync(ProposalBed.Proposer, proposal.Id,
            new ApprovalChoices(new string('t', 81)), CancellationToken.None);

        Assert.That((outcome.Refusal, _bed.Host.Created.Count), Is.EqualTo(((string?)"The title is 81 characters; the most is 80.", 0)));
    }

    [Test]
    public async Task ApproveAsync_LinksTheProposerAsBlockedByTheNewCardWhenTheProposalAskedToWait()
    {
        Proposal proposal = await _bed.ProposeAsync(wait: true);

        await ApproveAsync(proposal);

        Assert.That(_bed.Host.Linked, Is.EqualTo(new[] { (ProposalBed.Proposer, "fix-the-null-total") }));
    }

    [Test]
    public async Task ApproveAsync_MakesNoLinkWhenTheOwnerTurnsWaitingOff()
    {
        Proposal proposal = await _bed.ProposeAsync(wait: true);

        ApprovalOutcome outcome = await _bed.Service.ApproveAsync(ProposalBed.Proposer, proposal.Id,
            new ApprovalChoices(WaitForIt: false), CancellationToken.None);

        Assert.That((_bed.Host.Linked.Count, outcome.Proposal!.WaitForIt), Is.EqualTo((0, false)));
    }

    [Test]
    public async Task ApproveAsync_StartsAFreshProposalAsAFirstRun()
    {
        Proposal proposal = await _bed.ProposeAsync();

        await ApproveAsync(proposal);

        Assert.That((_bed.Host.StartedFresh, _bed.Host.StartedFork.Count), Is.EqualTo((new[] { "fix-the-null-total" }, 0)));
    }

    [Test]
    public async Task ApproveAsync_StartsAForkProposalAsAForkOfTheProposerOpeningWithItsWords()
    {
        Proposal proposal = await _bed.ProposeAsync(kind: "fork");

        await ApproveAsync(proposal);

        Assert.Multiple(() =>
        {
            Assert.That(_bed.Host.StartedFork, Is.EqualTo(new[] { (ProposalBed.Proposer, "fix-the-null-total", proposal.Opening) }));
            Assert.That(_bed.Host.StartedFresh, Is.Empty);
        });
    }

    [Test]
    public async Task ApproveAsync_StartsNothingWhenTheOwnerTurnsStartNowOff()
    {
        Proposal proposal = await _bed.ProposeAsync(kind: "fork");

        ApprovalOutcome outcome = await _bed.Service.ApproveAsync(ProposalBed.Proposer, proposal.Id,
            new ApprovalChoices(StartNow: false), CancellationToken.None);

        Assert.That((outcome.Approved, _bed.Host.StartedFork.Count, _bed.Host.StartedFresh.Count), Is.EqualTo((true, 0, 0)));
    }

    [Test]
    public async Task ApproveAsync_KeepsTheCardAndTheApprovalAndSaysWhyWhenTheStartIsRefused()
    {
        Proposal proposal = await _bed.ProposeAsync(kind: "fork");
        _bed.Host.StartProblem = "Its fork was not started. The transcript is not on disk.";

        ApprovalOutcome outcome = await ApproveAsync(proposal);
        Proposal stored = await _bed.StoredAsync(proposal.Id);
        const string said = "Card \"Fix the null total\" (fix-the-null-total) was made. Its fork was not started. The transcript is not on disk.";

        Assert.Multiple(() =>
        {
            Assert.That((outcome.Refusal, outcome.Approved), Is.EqualTo(((string?)null, true)));
            Assert.That(outcome.Problems, Is.EqualTo(new[] { said }));
            Assert.That((stored.State, stored.StartProblem), Is.EqualTo((ProposalState.Approved, (string?)said)));
            Assert.That(_bed.Cards.Select(card => card.Key), Does.Contain("fix-the-null-total"));
        });
    }

    [Test]
    public async Task ApproveAsync_SaysWhenTheLinkAskedForCouldNotBeMade()
    {
        Proposal proposal = await _bed.ProposeAsync(wait: true);
        _bed.Host.LinkProblem = "Refused: this link would make a cycle of blocked cards.";

        ApprovalOutcome outcome = await ApproveAsync(proposal);

        Assert.That(outcome.Problems.Single(), Is.EqualTo(
            "Card \"Review the errors\" was not linked as blocked by \"Fix the null total\": Refused: this link would make a cycle of blocked cards."));
    }

    [Test]
    public async Task ApproveAsync_TellsTheProposingCardWhichCardItsProposalBecame()
    {
        Proposal proposal = await _bed.ProposeAsync();

        await ApproveAsync(proposal);
        SessionMessage message = _bed.Mailbox.Pending(ProposalBed.Proposer).Single();

        Assert.Multiple(() =>
        {
            Assert.That(message.Text, Is.EqualTo(
                $"Proposal {proposal.Id} (\"Fix the null total\") was approved: it is now card \"Fix the null total\" (fix-the-null-total)."));
            Assert.That((message.Kind, message.Urgency, message.SessionId), Is.EqualTo((ProposalText.ApprovedKind, MessageUrgency.Normal, (string?)null)));
            Assert.That(_bed.Kinds.Require(ProposalText.ApprovedKind).DeliverMidTurn, Is.True);
        });
    }

    [Test]
    public async Task ApproveAsync_KeepsTheCardAndTheApprovalAndSaysSoWhenTheProposerCannotBeTold()
    {
        Proposal proposal = await _bed.ProposeAsync();
        ProposalService untold = new(_bed.Store, () => [.. _bed.Cards], _bed.Host, _bed.Log, _bed.Mailbox, new MessageKinds(), _bed.Clock,
            _bed.CardsRoot);

        ApprovalOutcome outcome = await untold.ApproveAsync(ProposalBed.Proposer, proposal.Id, new ApprovalChoices(StartNow: false),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Approved, Is.True);
            Assert.That(outcome.Problems.Single(), Does.StartWith(
                "Card \"Review the errors\" was not told of the approval: The message kind 'proposals.approved' is not registered."));
            Assert.That(_bed.StoredAsync(proposal.Id).Result.MadeCardKey, Is.EqualTo("fix-the-null-total"));
        });
    }

    [Test]
    public async Task ApproveAsync_RefusesAProposalAlreadyApprovedNamingItsState()
    {
        Proposal proposal = await _bed.ProposeAsync();
        await ApproveAsync(proposal);

        ApprovalOutcome again = await ApproveAsync(proposal);

        Assert.That((again.Refusal, _bed.Host.Created.Count), Is.EqualTo(((string?)$"Proposal {proposal.Id} is already approved.", 1)));
    }

    [Test]
    public async Task ApproveAsync_RefusesAProposalAlreadyRejectedNamingItsState()
    {
        Proposal proposal = await _bed.ProposeAsync();
        await _bed.Service.RejectAsync(ProposalBed.Proposer, proposal.Id, null, CancellationToken.None);

        ApprovalOutcome outcome = await ApproveAsync(proposal);

        Assert.That((outcome.Refusal, _bed.Host.Created.Count), Is.EqualTo(((string?)$"Proposal {proposal.Id} is already rejected.", 0)));
    }

    [Test]
    public async Task ApproveAsync_RefusesAProposalAlreadyWithdrawnNamingItsState()
    {
        Proposal proposal = await _bed.ProposeAsync();
        await _bed.Service.WithdrawAsync(ProposalBed.Proposer, proposal.Id, CancellationToken.None);

        ApprovalOutcome outcome = await ApproveAsync(proposal);

        Assert.That(outcome.Refusal, Is.EqualTo($"Proposal {proposal.Id} is already withdrawn."));
    }

    [Test]
    public async Task ApproveAsync_MakesNoCardWhenTheProposingCardHasLeftTheBoard()
    {
        Proposal proposal = await _bed.ProposeAsync();
        _bed.Cards.RemoveAll(card => card.Key == ProposalBed.Proposer);

        ApprovalOutcome outcome = await ApproveAsync(proposal);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Refusal, Is.EqualTo(
                "The proposing card errors-card is no longer on the board, so its directories are not known and no card was made."));
            Assert.That(_bed.StoredAsync(proposal.Id).Result.State, Is.EqualTo(ProposalState.Waiting));
        });
    }

    [Test]
    public async Task RejectAsync_MarksTheProposalRejectedAndTellsTheProposingCardWithTheNote()
    {
        Proposal proposal = await _bed.ProposeAsync();

        ApprovalOutcome outcome = await _bed.Service.RejectAsync(ProposalBed.Proposer, proposal.Id, " Already fixed on the main branch. ", CancellationToken.None);
        SessionMessage message = _bed.Mailbox.Pending(ProposalBed.Proposer).Single();

        Assert.Multiple(() =>
        {
            Assert.That((outcome.Refusal, outcome.Proposal!.State, outcome.Proposal.OwnerNote),
                Is.EqualTo(((string?)null, ProposalState.Rejected, (string?)"Already fixed on the main branch.")));
            Assert.That(message.Text, Is.EqualTo(
                $"Proposal {proposal.Id} (\"Fix the null total\") was rejected. Note: Already fixed on the main branch."));
            Assert.That((message.Kind, message.Urgency), Is.EqualTo((ProposalText.RejectedKind, MessageUrgency.Normal)));
            Assert.That(_bed.Host.Created, Is.Empty);
        });
    }

    [Test]
    public async Task RejectAsync_WithoutANoteSaysOnlyThatItWasRejected()
    {
        Proposal proposal = await _bed.ProposeAsync();

        await _bed.Service.RejectAsync(ProposalBed.Proposer, proposal.Id, "  ", CancellationToken.None);

        Assert.That(_bed.Mailbox.Pending(ProposalBed.Proposer).Single().Text,
            Is.EqualTo($"Proposal {proposal.Id} (\"Fix the null total\") was rejected."));
    }

    [Test]
    public async Task RejectAsync_RefusesANoteOverThreeHundredCharacters()
    {
        Proposal proposal = await _bed.ProposeAsync();

        ApprovalOutcome outcome = await _bed.Service.RejectAsync(ProposalBed.Proposer, proposal.Id, new string('n', 301), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Refusal, Is.EqualTo("The note is 301 characters; the most is 300."));
            Assert.That(_bed.StoredAsync(proposal.Id).Result.State, Is.EqualTo(ProposalState.Waiting));
        });
    }

    [Test]
    public async Task RejectAsync_RefusesAProposalAlreadyApprovedAndSendsNothingMore()
    {
        Proposal proposal = await _bed.ProposeAsync();
        await ApproveAsync(proposal);

        ApprovalOutcome outcome = await _bed.Service.RejectAsync(ProposalBed.Proposer, proposal.Id, null, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Refusal, Is.EqualTo($"Proposal {proposal.Id} is already approved."));
            Assert.That(_bed.Mailbox.Pending(ProposalBed.Proposer).Select(message => message.Kind), Is.EqualTo(new[] { ProposalText.ApprovedKind }));
        });
    }

    [Test]
    public async Task WithdrawAsync_TakesAWaitingProposalBackAndTellsNobody()
    {
        Proposal proposal = await _bed.ProposeAsync();

        ProposalOutcome outcome = await _bed.Service.WithdrawAsync(ProposalBed.Proposer, proposal.Id, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((outcome.Refusal, outcome.Proposal!.State), Is.EqualTo(((string?)null, ProposalState.Withdrawn)));
            Assert.That(_bed.Store.WaitingAsync(CancellationToken.None).Result, Is.Empty);
            Assert.That(_bed.Mailbox.Pending(ProposalBed.Proposer), Is.Empty);
        });
    }

    [Test]
    public async Task WithdrawAsync_RefusesAProposalThatIsNoLongerWaiting()
    {
        Proposal proposal = await _bed.ProposeAsync();
        await ApproveAsync(proposal);

        ProposalOutcome outcome = await _bed.Service.WithdrawAsync(ProposalBed.Proposer, proposal.Id, CancellationToken.None);

        Assert.That(outcome.Refusal, Is.EqualTo($"Proposal {proposal.Id} is already approved."));
    }

    [Test]
    public async Task WithdrawAsync_RefusesAnotherCardsProposal()
    {
        Proposal proposal = await _bed.ProposeAsync();

        ProposalOutcome outcome = await _bed.Service.WithdrawAsync(ProposalBed.Other, proposal.Id, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Refusal, Is.EqualTo($"There is no proposal {proposal.Id} on card other-card."));
            Assert.That(_bed.StoredAsync(proposal.Id).Result.State, Is.EqualTo(ProposalState.Waiting));
        });
    }

    [Test]
    public async Task ListAsync_SaysWhenTheCardAnApprovedProposalBecameHasBeenRemoved()
    {
        Proposal kept = await _bed.ProposeAsync("Kept work");
        Proposal removed = await _bed.ProposeAsync("Removed work");
        await ApproveAsync(kept);
        await ApproveAsync(removed);
        _bed.Cards.RemoveAll(card => card.Key == "removed-work");

        IReadOnlyList<ProposalView> views = await _bed.Service.ListAsync(ProposalBed.Proposer, CancellationToken.None);

        Assert.That(views.Select(view => (view.Proposal.Id, view.Proposal.State, view.MadeCardOnBoard)), Is.EqualTo(new[]
        {
            (kept.Id, ProposalState.Approved, true), (removed.Id, ProposalState.Approved, false),
        }));
    }

    [Test]
    public async Task OriginAsync_StillNamesTheProposerAfterTheProposersOwnFilesHaveGone()
    {
        string made = await _bed.ApprovedAsync("Child work");
        Directory.Delete(new CardPaths(_bed.CardsRoot).FolderFor(ProposalBed.Proposer), recursive: true);
        _bed.Cards.RemoveAll(card => card.Key == ProposalBed.Proposer);

        ProposalOrigin? origin = await _bed.Service.OriginAsync(made, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((origin!.ProposerKey, origin.ProposerTitle), Is.EqualTo((ProposalBed.Proposer, ProposalBed.ProposerTitle)));
            Assert.That(_bed.Cards.Select(card => card.Key), Does.Contain(made));
        });
    }

    private Task<ApprovalOutcome> ApproveAsync(Proposal proposal) =>
        _bed.Service.ApproveAsync(ProposalBed.Proposer, proposal.Id, new ApprovalChoices(), CancellationToken.None);
}
