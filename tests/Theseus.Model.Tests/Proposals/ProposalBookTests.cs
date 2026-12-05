using Theseus.Model.Abstractions;
using Theseus.Model.Proposals;

namespace Theseus.Tests.Proposals;

[TestFixture]
public class ProposalBookTests
{
    private static readonly DateTimeOffset Nine = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly ProposalCheckResult Passed = new(null, []);

    private string _directory = string.Empty;

    [SetUp]
    public void SetUp() => _directory = Path.Combine(Path.GetTempPath(), $"theseus-proposals-{Guid.NewGuid():N}");

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Test]
    public void Propose_TheSameTitleTwiceFromOneWorkstreamGivesOneProposal()
    {
        ProposalBook book = Book();

        ProposalOutcome first = book.Propose("auth-research", "s1", Request("Cache spike"), Passed);
        ProposalOutcome second = book.Propose("auth-research", "s2", Request("  cache   SPIKE ") with { Reason = "Updated." }, Passed);

        Assert.That(book.Pending, Has.Count.EqualTo(1));
        Assert.That(second.IsRepeat, Is.True);
        Assert.That(second.Proposal!.Id, Is.EqualTo(first.Proposal!.Id));
        Assert.That(book.Pending[0].Request.Reason, Is.EqualTo("Updated."));
        Assert.That(book.Pending[0].SessionId, Is.EqualTo("s2"));
    }

    [Test]
    public void Propose_RefusesTheFourthPendingProposalFromOneWorkstream()
    {
        ProposalBook book = Book();

        foreach (string? title in new[] { "One", "Two", "Three" })
        {
            Assert.That(book.Propose("auth-research", "s1", Request(title), Passed).Refusal, Is.Null);
        }

        ProposalOutcome fourth = book.Propose("auth-research", "s1", Request("Four"), Passed);

        Assert.That(fourth.Refusal, Does.Contain("3 proposals from this workstream are already waiting"));
        Assert.That(book.Propose("token-spike", "s9", Request("Four"), Passed).Refusal, Is.Null, "the limit is per workstream");
    }

    [Test]
    public void Propose_ADecidedProposalFreesItsPlace()
    {
        ProposalBook book = Book();
        List<string> ids = new[] { "One", "Two", "Three" }.Select(title => book.Propose("auth-research", "s1", Request(title), Passed).Proposal!.Id).ToList();

        book.Reject(ids[0], "Not now.");

        Assert.That(book.Propose("auth-research", "s1", Request("Four"), Passed).Refusal, Is.Null);
    }

    [Test]
    public void Propose_RefusesWhatTheCheckRefused()
    {
        ProposalBook book = Book();

        ProposalOutcome outcome = book.Propose("auth-research", "s1", Request("Cache spike"), ProposalCheckResult.Refused("No brief."));

        Assert.That(outcome.Refusal, Is.EqualTo("No brief."));
        Assert.That(book.All, Is.Empty);
    }

    [Test]
    public void Withdraw_WorksOnlyOnTheCallersOwnPendingProposal()
    {
        ProposalBook book = Book();
        string id = book.Propose("auth-research", "s1", Request("Cache spike"), Passed).Proposal!.Id;

        Assert.That(book.Withdraw("token-spike", "s9", id).Refusal, Does.Contain("another workstream"));

        ProposalOutcome withdrawn = book.Withdraw("auth-research", "s1", id);

        Assert.That(withdrawn.Proposal!.Status, Is.EqualTo(ProposalStatus.Withdrawn));
        Assert.That(book.Withdraw("auth-research", "s1", id).Refusal, Does.Contain("already withdrawn"));
    }

    [Test]
    public void Approve_RecordsTheCardItCreated()
    {
        ProposalBook book = Book();
        string id = book.Propose("auth-research", "s1", Request("Cache spike"), Passed).Proposal!.Id;

        book.Approve(id, "cache-spike");

        Assert.That(book.Find(id)!.Status, Is.EqualTo(ProposalStatus.Approved));
        Assert.That(book.Find(id)!.ResultingKey, Is.EqualTo("cache-spike"));
        Assert.That(book.Pending, Is.Empty);
        Assert.That(book.Reject(id, null).Refusal, Does.Contain("already approved"));
    }

    [Test]
    public void Create_RecordsTheCardItsSessionMade_WithoutTheOwner()
    {
        ProposalBook book = Book();
        string id = book.Propose("auth-research", "s1", Request("Cache spike"), Passed, capped: false).Proposal!.Id;

        book.Create(id, "cache-spike");

        Assert.Multiple(() =>
        {
            Assert.That(book.Find(id)!.Status, Is.EqualTo(ProposalStatus.Approved));
            Assert.That(book.Find(id)!.MadeBySession, Is.True);
            Assert.That(book.Find(id)!.ResultingKey, Is.EqualTo("cache-spike"));
            Assert.That(WorkstreamDescendants.Of("auth-research", book.All), Is.Empty, "not approved by the owner, so no descendant");
        });
    }

    [Test]
    public void ACardASessionMade_IsNoAdHocAncestorsDescendant()
    {
        ProposalBook book = Book();
        string approved = book.Propose("ad-hoc", "s1", Request("Approved one"), Passed).Proposal!.Id;
        book.Approve(approved, "approved-one");
        string made = book.Propose("approved-one", "s2", Request("Made one"), Passed, capped: false).Proposal!.Id;
        book.Create(made, "made-one");

        Assert.That(WorkstreamDescendants.Of("ad-hoc", book.All), Is.EqualTo(new[] { "approved-one" }),
            "the owner never approved made-one (review of PR 1, finding 1)");
    }

    [Test]
    public void MadeBySession_SurvivesARestart()
    {
        string path = Path.Combine(Path.GetTempPath(), $"theseus-proposals-{Guid.NewGuid():N}.json");

        try
        {
            ProposalBook book = new ProposalBook(new ProposalStateStore(path), new FixedClock(DateTimeOffset.UnixEpoch));
            string id = book.Propose("auth-research", "s1", Request("Cache spike"), Passed, capped: false).Proposal!.Id;
            book.Create(id, "cache-spike");

            ProposalBook reopened = new ProposalBook(new ProposalStateStore(path), new FixedClock(DateTimeOffset.UnixEpoch));

            Assert.That(reopened.Find(id)!.MadeBySession, Is.True);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void AnUncappedProposal_IsFiled_PastTheCap()
    {
        ProposalBook book = Book();

        for (int each = 0; each < ProposalBook.MaximumPending; each++)
        {
            book.Propose("auth-research", "s1", Request($"Spike {each}"), Passed);
        }

        Assert.Multiple(() =>
        {
            Assert.That(book.Propose("auth-research", "s1", Request("One more"), Passed).Refusal, Does.Contain("already waiting"));
            Assert.That(book.Propose("auth-research", "s1", Request("One more"), Passed, capped: false).Refusal, Is.Null);
        });
    }

    [Test]
    public void Reject_KeepsNigelsNoteForTheProposer()
    {
        ProposalBook book = Book();
        string id = book.Propose("auth-research", "s1", Request("Cache spike"), Passed).Proposal!.Id;

        book.Reject(id, "  Fold it into the research.  ");

        Assert.That(book.From("auth-research")[0].DecisionNote, Is.EqualTo("Fold it into the research."));
    }

    [Test]
    public void AProposalSurvivesARestart()
    {
        string id = Book().Propose("auth-research", "s1", Request("Cache spike"), new ProposalCheckResult(null, ["Looks like X."]))
            .Proposal!.Id;

        ProposalBook reopened = Book();

        Assert.That(reopened.Pending.Single().Id, Is.EqualTo(id));
        Assert.That(reopened.Pending.Single().Request.Brief, Is.EqualTo(@"C:\work\proposals\cache-spike\BRIEF.md"));
        Assert.That(reopened.Pending.Single().Warnings, Is.EqualTo(new[] { "Looks like X." }));
    }

    [Test]
    public void Changed_IsRaisedForEachChangeButNotForARefusal()
    {
        ProposalBook book = Book();
        int raised = 0;
        book.Changed += (_, _) => raised++;

        string id = book.Propose("auth-research", "s1", Request("Cache spike"), Passed).Proposal!.Id;
        book.Withdraw("token-spike", "s9", id);
        book.Reject(id, null);

        Assert.That(raised, Is.EqualTo(2));
    }

    private ProposalBook Book() =>
        new(new ProposalStateStore(Path.Combine(_directory, "proposals.json")), new FixedClock(Nine));

    private static ProposalRequest Request(string title) =>
        new(title, @"C:\work\proposals\cache-spike\BRIEF.md", true, null, "A verdict.", [], null);

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }
}
