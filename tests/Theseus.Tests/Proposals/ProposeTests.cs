using Theseus.Core.Cards;
using Theseus.Core.Proposals;

namespace Theseus.Tests.Proposals;

[TestFixture]
public class ProposeTests
{
    private ProposalBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new ProposalBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task ProposeAsync_RecordsAWaitingProposalWithTheOpeningExactlyAsGiven()
    {
        const string opening = "  Fix the null total.\n\nStart with the brief.  ";

        ProposalOutcome outcome = await _bed.Service.ProposeAsync(
            _bed.Request(opening: opening, criteria: [" The importer test passes. ", "No new warnings."], kind: "FORK", issue: "abc-123",
                wait: true, reportBack: " The commit and what you found. "), CancellationToken.None);
        Proposal stored = await _bed.StoredAsync(outcome.Proposal!.Id);

        Assert.Multiple(() =>
        {
            Assert.That((outcome.Refusal, outcome.Updated), Is.EqualTo(((string?)null, false)));
            Assert.That((stored.CardKey, stored.SessionId, stored.State), Is.EqualTo((ProposalBed.Proposer, ProposalBed.ProposerSession, ProposalState.Waiting)));
            Assert.That(stored.Opening, Is.EqualTo(opening));
            Assert.That((stored.Title, stored.Brief, stored.Kind, stored.Issue, stored.WaitForIt, stored.ReportBack),
                Is.EqualTo(("Fix the null total", _bed.Brief, ProposalKind.Fork, (string?)"ABC-123", true, (string?)"The commit and what you found.")));
            Assert.That(stored.DoneCriteria, Is.EqualTo(new[] { "The importer test passes.", "No new warnings." }));
            Assert.That(stored.CreatedUtc, Is.EqualTo(_bed.Clock.UtcNow));
            Assert.That(_bed.Mailbox.Pending(ProposalBed.Proposer), Is.Empty);
        });
    }

    [Test]
    public async Task ProposeAsync_RefusesAMissingTitle() =>
        Assert.That(await RefusalAsync(_bed.Request(title: "  ")), Is.EqualTo("title is required."));

    [Test]
    public async Task ProposeAsync_RefusesATitleOverEightyCharacters() =>
        Assert.That(await RefusalAsync(_bed.Request(title: new string('t', 81))), Is.EqualTo("title is 81 characters; the most is 80."));

    [Test]
    public async Task ProposeAsync_RefusesAMissingOpening() =>
        Assert.That(await RefusalAsync(_bed.Request(opening: null)), Is.EqualTo("opening is required."));

    [Test]
    public async Task ProposeAsync_RefusesAnOpeningOverTwoThousandCharacters() =>
        Assert.That(await RefusalAsync(_bed.Request(opening: new string('o', 2001))), Is.EqualTo("opening is 2001 characters; the most is 2000."));

    [Test]
    public async Task ProposeAsync_RefusesAMissingBrief() =>
        Assert.That(await RefusalAsync(_bed.Request(noBrief: true)), Is.EqualTo("brief is required: the full path of a file describing the work."));

    [Test]
    public async Task ProposeAsync_RefusesABriefThatIsNotAFullPath() =>
        Assert.That(await RefusalAsync(_bed.Request(brief: "brief.md")), Is.EqualTo("brief must be a full path; 'brief.md' is not."));

    [Test]
    public async Task ProposeAsync_RefusesABriefThatDoesNotExist()
    {
        string missing = Path.Combine(_bed.Work, "missing.md");

        Assert.That(await RefusalAsync(_bed.Request(brief: missing)), Is.EqualTo($"brief {missing} does not exist."));
    }

    [Test]
    public async Task ProposeAsync_RefusesABriefThatIsAFolder() =>
        Assert.That(await RefusalAsync(_bed.Request(brief: _bed.Work)), Is.EqualTo($"brief {_bed.Work} is a folder, not a file."));

    [Test]
    public async Task ProposeAsync_RefusesABriefOverTwoHundredAndFiftySixKilobytes()
    {
        string large = Path.Combine(_bed.Work, "large.md");
        File.WriteAllBytes(large, new byte[(256 * 1024) + 1]);

        Assert.That(await RefusalAsync(_bed.Request(brief: large)), Is.EqualTo($"brief {large} is 262145 bytes; the most is 262144."));
    }

    [Test]
    public async Task ProposeAsync_RefusesABriefThatIsAnotherCardsHandoverNotes()
    {
        _bed.Handovers[ProposalBed.Other] = _bed.Brief.ToUpperInvariant();

        Assert.That(await RefusalAsync(_bed.Request()),
            Is.EqualTo($"brief {_bed.Brief} is the handover notes of card \"Other work\" (other-card); a brief is a file of its own."));
    }

    [Test]
    public async Task ProposeAsync_AcceptsTheProposersOwnHandoverNotesAsTheBrief()
    {
        _bed.Handovers[ProposalBed.Proposer] = _bed.Brief;

        Assert.That(await RefusalAsync(_bed.Request()), Is.Null);
    }

    [Test]
    public async Task ProposeAsync_RefusesMissingDoneCriteria() =>
        Assert.That(await RefusalAsync(_bed.Request(noCriteria: true)), Is.EqualTo("done_criteria is required: 1 to 12 short lines."));

    [Test]
    public async Task ProposeAsync_RefusesMoreThanTwelveDoneCriteria() =>
        Assert.That(await RefusalAsync(_bed.Request(criteria: [.. Enumerable.Range(1, 13).Select(number => $"Line {number}")])),
            Is.EqualTo("done_criteria has 13 lines; the most is 12."));

    [Test]
    public async Task ProposeAsync_RefusesAnEmptyDoneCriteriaLine() =>
        Assert.That(await RefusalAsync(_bed.Request(criteria: ["Tests pass.", "  "])), Is.EqualTo("A done_criteria line is empty."));

    [Test]
    public async Task ProposeAsync_RefusesADoneCriteriaLineThatIsNotShort() =>
        Assert.That(await RefusalAsync(_bed.Request(criteria: [new string('c', 201)])),
            Is.EqualTo($"The done_criteria line starting '{new string('c', 40)}' is not one line of at most 200 characters."));

    [Test]
    public async Task ProposeAsync_RefusesAKindThatIsNeitherForkNorFresh() =>
        Assert.That(await RefusalAsync(_bed.Request(kind: "clone")), Is.EqualTo("kind is required: fork or fresh."));

    [Test]
    public async Task ProposeAsync_RefusesAnIssueThatIsNotAnIssueKey() =>
        Assert.That(await RefusalAsync(_bed.Request(issue: "the importer bug")), Is.EqualTo("issue must be an issue key, for example ABC-123."));

    [Test]
    public async Task ProposeAsync_RefusesAReportBackOverThreeHundredCharacters() =>
        Assert.That(await RefusalAsync(_bed.Request(reportBack: new string('r', 301))), Is.EqualTo("report_back is 301 characters; the most is 300."));

    [Test]
    public async Task ProposeAsync_RefusesAProposerThatIsNotOnTheBoard() =>
        Assert.That(await RefusalAsync(_bed.Request(card: "gone-card")),
            Is.EqualTo("The card gone-card that launched this session is no longer on the board."));

    [Test]
    public async Task ProposeAsync_RefusesAnArchivedProposer()
    {
        _bed.Replace(_bed.Card(ProposalBed.Proposer, ProposalBed.ProposerTitle, ProposalBed.ProposerSession, archived: true));

        Assert.That(await RefusalAsync(_bed.Request()),
            Is.EqualTo("Card \"Review the errors\" (errors-card) is archived; an archived card cannot propose."));
    }

    [Test]
    public async Task ProposeAsync_RefusesAForkFromACardWithNoSessionOnRecord() =>
        Assert.That(await RefusalAsync(_bed.Request(kind: "fork", card: ProposalBed.Other)),
            Is.EqualTo("kind fork needs a session to fork from, and card other-card has no session on record."));

    [Test]
    public async Task ProposeAsync_RefusesAFourthProposalWhileThreeWait()
    {
        Proposal first = await _bed.ProposeAsync("One");
        Proposal second = await _bed.ProposeAsync("Two");
        Proposal third = await _bed.ProposeAsync("Three");

        string? refusal = await RefusalAsync(_bed.Request(title: "Four"));

        Assert.Multiple(() =>
        {
            Assert.That(refusal, Is.EqualTo(
                $"Card errors-card has 3 proposals waiting for the owner ({first.Id}, {second.Id}, {third.Id}); the most is 3."));
            Assert.That(_bed.Store.ReadAsync(ProposalBed.Proposer, CancellationToken.None).Result.Proposals, Has.Count.EqualTo(3));
        });
    }

    [Test]
    public async Task ProposeAsync_AcceptsAnotherOnceOneOfThreeIsNoLongerWaiting()
    {
        Proposal first = await _bed.ProposeAsync("One");
        await _bed.ProposeAsync("Two");
        await _bed.ProposeAsync("Three");
        await _bed.Service.WithdrawAsync(ProposalBed.Proposer, first.Id, CancellationToken.None);

        Assert.That(await RefusalAsync(_bed.Request(title: "Four")), Is.Null);
    }

    [Test]
    public async Task ProposeAsync_UnderTheTitleOfAWaitingProposalUpdatesThatOneAndReturnsItsId()
    {
        Proposal first = await _bed.ProposeAsync("Fix the null total");
        _bed.Clock.Advance(TimeSpan.FromMinutes(5));

        ProposalOutcome again = await _bed.Service.ProposeAsync(
            _bed.Request(title: "  fix THE null total ", opening: "A better opening.", kind: "fork", wait: true), CancellationToken.None);
        IReadOnlyList<Proposal> stored = (await _bed.Store.ReadAsync(ProposalBed.Proposer, CancellationToken.None)).Proposals;

        Assert.Multiple(() =>
        {
            Assert.That((again.Proposal!.Id, again.Updated), Is.EqualTo((first.Id, true)));
            Assert.That(stored, Has.Count.EqualTo(1));
            Assert.That((stored[0].Title, stored[0].Opening, stored[0].Kind, stored[0].WaitForIt),
                Is.EqualTo(("fix THE null total", "A better opening.", ProposalKind.Fork, true)));
            Assert.That((stored[0].CreatedUtc, stored[0].UpdatedUtc), Is.EqualTo((first.CreatedUtc, _bed.Clock.UtcNow)));
        });
    }

    [Test]
    public async Task ProposeAsync_UnderTheTitleOfADecidedProposalMakesANewOne()
    {
        Proposal first = await _bed.ProposeAsync("Fix the null total");
        await _bed.Service.RejectAsync(ProposalBed.Proposer, first.Id, null, CancellationToken.None);

        ProposalOutcome again = await _bed.Service.ProposeAsync(_bed.Request(), CancellationToken.None);

        Assert.That((again.Proposal!.Id == first.Id, again.Updated), Is.EqualTo((false, false)));
    }

    [Test]
    public async Task ProposeAsync_LetsACardMadeFromAProposalPropose()
    {
        string child = await _bed.ApprovedAsync("Child work");

        ProposalOutcome outcome = await _bed.Service.ProposeAsync(_bed.Request(title: "Grandchild work", card: child), CancellationToken.None);

        Assert.That(outcome.Refusal, Is.Null);
    }

    [Test]
    public async Task ProposeAsync_RefusesACardMadeFromAProposalOfACardThatWasItselfMadeFromOne()
    {
        string child = await _bed.ApprovedAsync("Child work");
        string grandchild = await _bed.ApprovedAsync("Grandchild work", card: child);

        string? refusal = await RefusalAsync(_bed.Request(title: "One level too far", card: grandchild));

        Assert.Multiple(() =>
        {
            Assert.That(refusal, Is.EqualTo(
                "Card grandchild-work was made from a proposal by card child-work, which was itself made from a proposal. A card at that depth cannot propose."));
            Assert.That(_bed.Store.ReadAsync(child, CancellationToken.None).Result.Origin!.Depth, Is.EqualTo(1));
            Assert.That(_bed.Store.ReadAsync(grandchild, CancellationToken.None).Result.Origin!.Depth, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task ReadAsync_GivesBackWhatWasWrittenForACard()
    {
        Proposal proposal = await _bed.ProposeAsync(wait: true, reportBack: "The commit.", issue: "ABC-123");
        ProposalStore fresh = new(new CardDataStore(_bed.CardsRoot), _bed.CardsRoot);

        CardProposals read = await fresh.ReadAsync(ProposalBed.Proposer, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(read.SchemaVersion, Is.EqualTo(1));
            Assert.That(read.Proposals.Single() with { DoneCriteria = proposal.DoneCriteria }, Is.EqualTo(proposal));
            Assert.That(read.Proposals.Single().DoneCriteria, Is.EqualTo(proposal.DoneCriteria));
            Assert.That(read.Origin, Is.Null);
            Assert.That(fresh.WaitingAsync(CancellationToken.None).Result.Select(waiting => waiting.Id), Is.EqualTo(new[] { proposal.Id }));
        });
    }

    [Test]
    public async Task ReadAsync_RefusesASectionWrittenByAnOlderSchema()
    {
        await _bed.Data.WriteAsync(ProposalBed.Proposer, CardProposals.Section, new CardProposals { SchemaVersion = 0 }, CancellationToken.None);

        CardDataException refused = Assert.ThrowsAsync<CardDataException>(
            () => _bed.Store.ReadAsync(ProposalBed.Proposer, CancellationToken.None))!;

        Assert.That(refused.Message, Does.Contain("proposals.json").And.Contain("schema version 0").And.Contain("reads version 1"));
    }

    private async Task<string?> RefusalAsync(ProposalRequest request) =>
        (await _bed.Service.ProposeAsync(request, CancellationToken.None)).Refusal;
}
