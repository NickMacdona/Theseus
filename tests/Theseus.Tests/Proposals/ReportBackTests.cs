using Theseus.Core.Cards;
using Theseus.Core.Mailbox;
using Theseus.Core.Proposals;

namespace Theseus.Tests.Proposals;

[TestFixture]
public class ReportBackTests
{
    private const string MadeSession = "b2b2b2b2-1111-4222-8333-444455556666";

    private ProposalBed _bed = null!;
    private string _made = null!;
    private string _proposal = null!;

    [SetUp]
    public async Task SetUp()
    {
        _bed = new ProposalBed();
        _made = await _bed.ApprovedAsync("Fix the null total");
        _proposal = (await _bed.Store.ReadAsync(ProposalBed.Proposer, CancellationToken.None)).Proposals.Single().Id;
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task ReportBackAsync_KeepsTheReportOnTheProposalAndDeliversItNamingTheReportingCard()
    {
        ReportOutcome outcome = await ReportAsync("Fixed in the importer; the test passes.");
        SessionMessage message = Reports().Single();
        Proposal stored = await _bed.StoredAsync(_proposal);

        Assert.Multiple(() =>
        {
            Assert.That((outcome.Refusal, outcome.MessageId), Is.EqualTo(((string?)null, (string?)message.Id)));
            Assert.That(message.Text, Is.EqualTo(
                $"Report from card \"Fix the null total\" (fix-the-null-total) on proposal {_proposal}: Fixed in the importer; the test passes."));
            Assert.That((message.CardKey, message.Urgency, message.Pointer), Is.EqualTo((ProposalBed.Proposer, MessageUrgency.Normal, (string?)null)));
            Assert.That(_bed.Kinds.Require(ProposalText.ReportKind).DeliverMidTurn, Is.True);
            Assert.That(stored.Report, Is.EqualTo(new ProposalReport("Fixed in the importer; the test passes.", null, _bed.Clock.UtcNow, MadeSession)));
            Assert.That(stored.State, Is.EqualTo(ProposalState.Approved));
        });
    }

    [Test]
    public async Task ReportBackAsync_NamesTheFileOfALongerDocument()
    {
        string document = Path.Combine(_bed.Work, "findings.md");
        File.WriteAllText(document, "Findings.");

        await ReportAsync("Fixed.", document);

        Assert.Multiple(() =>
        {
            Assert.That(Reports().Single().Text, Does.EndWith($"on proposal {_proposal}: Fixed.\nFile: {document}"));
            Assert.That(_bed.StoredAsync(_proposal).Result.Report!.File, Is.EqualTo(document));
        });
    }

    [Test]
    public async Task ReportBackAsync_CalledAgainKeepsTheLatestAndDeliversEach()
    {
        await ReportAsync("First findings.");
        _bed.Clock.Advance(TimeSpan.FromMinutes(10));
        await ReportAsync("Final findings.");

        Assert.Multiple(() =>
        {
            Assert.That(Reports().Select(message => message.Text[^15..]), Is.EqualTo(new[] { "First findings.", "Final findings." }));
            Assert.That(_bed.StoredAsync(_proposal).Result.Report, Is.EqualTo(new ProposalReport("Final findings.", null, _bed.Clock.UtcNow, MadeSession)));
        });
    }

    [Test]
    public async Task ReportBackAsync_PutsAReportTooLongForAMessageInAFileTheMessagePointsAt()
    {
        string text = new('f', 1500);

        await ReportAsync(text);
        SessionMessage message = Reports().Single();
        string framed = $"Report from card \"Fix the null total\" (fix-the-null-total) on proposal {_proposal}: {text}";

        Assert.Multiple(() =>
        {
            Assert.That(message.Text, Is.EqualTo(
                $"Report from card \"Fix the null total\" (fix-the-null-total) on proposal {_proposal}: {framed.Length} characters, in the file named below."));
            Assert.That(message.Pointer, Does.StartWith(new CardPaths(_bed.CardsRoot).FolderFor(ProposalBed.Proposer)));
            Assert.That(File.ReadAllText(message.Pointer!), Is.EqualTo(framed));
        });
    }

    [Test]
    public async Task ReportBackAsync_RefusesACardThatWasNotMadeFromAProposal()
    {
        ReportOutcome outcome = await _bed.Service.ReportBackAsync(ProposalBed.Other, "Other work", MadeSession, "Done.", null, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Refusal, Is.EqualTo("Card other-card was not made from a proposal, so there is no proposing card to report to."));
            Assert.That(Reports(), Is.Empty);
        });
    }

    [Test]
    public async Task ReportBackAsync_RefusesAnEmptyReport() =>
        Assert.That((await ReportAsync("  ")).Refusal, Is.EqualTo("text is required."));

    [Test]
    public async Task ReportBackAsync_RefusesAReportOverTwoThousandCharacters() =>
        Assert.That((await ReportAsync(new string('r', 2001))).Refusal, Is.EqualTo("text is 2001 characters; the most is 2000."));

    [Test]
    public async Task ReportBackAsync_RefusesAFileThatDoesNotExist()
    {
        string missing = Path.Combine(_bed.Work, "missing.md");

        ReportOutcome outcome = await ReportAsync("Fixed.", missing);

        Assert.That((outcome.Refusal, Reports().Count), Is.EqualTo(((string?)$"file {missing} does not exist.", 0)));
    }

    [Test]
    public async Task ReportBackAsync_SaysTheReportWasNotDeliveredWhenTheProposingCardHasLeftTheBoard()
    {
        _bed.Cards.RemoveAll(card => card.Key == ProposalBed.Proposer);

        ReportOutcome outcome = await ReportAsync("Fixed.");

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Refusal, Is.EqualTo(
                $"The proposing card \"Review the errors\" (errors-card) or its proposal {_proposal} is no longer on the board; the report was not delivered."));
            Assert.That(Reports(), Is.Empty);
        });
    }

    private Task<ReportOutcome> ReportAsync(string text, string? file = null) =>
        _bed.Service.ReportBackAsync(_made, "Fix the null total", MadeSession, text, file, CancellationToken.None);

    private List<SessionMessage> Reports() =>
        [.. _bed.Mailbox.Pending(ProposalBed.Proposer).Where(message => message.Kind == ProposalText.ReportKind)];
}
