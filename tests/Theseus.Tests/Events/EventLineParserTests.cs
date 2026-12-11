using Theseus.Core.Events;

namespace Theseus.Tests.Events;

[TestFixture]
public class EventLineParserTests
{
    [Test]
    public void Parse_ReadsAStateLineWithItsChecksAndThreads()
    {
        const string line = """
            {"v":1,"type":"pr.state","at":"2030-01-02T09:05:00Z","repo":"sample-repo","pullRequest":{"id":123,"url":"https://example.test/pr/123","title":"Add the thing","sourceBranch":"refs/heads/feature/sample","targetBranch":"refs/heads/main"},"status":"active","headCommit":"2222222","targetHeadCommit":"4c4c4c4","mergeCommit":null,"checks":[{"id":"b","name":"Validate","kind":"build","state":"passed","commit":"2222222"},{"id":"a","name":"Reviewers","kind":"policy","state":"failed","commit":null}],"threads":{"open":2,"resolved":5}}
            """;

        PullRequestState state = ((EventLine.State)EventLineParser.Parse(line, Pr.T0)).Value;

        Assert.Multiple(() =>
        {
            Assert.That(state.AtUtc, Is.EqualTo(Pr.T0.AddMinutes(5)));
            Assert.That(state.Repo, Is.EqualTo("sample-repo"));
            Assert.That(state.PullRequest, Is.EqualTo(new PullRequestRef(123, "https://example.test/pr/123", "Add the thing",
                "refs/heads/feature/sample", "refs/heads/main")));
            Assert.That((state.Status, state.HeadCommit, state.TargetHeadCommit, state.MergeCommit),
                Is.EqualTo((PullRequestStatus.Active, "2222222", "4c4c4c4", (string?)null)));
            Assert.That(state.Checks, Is.EqualTo(new[]
            {
                new PullRequestCheck("a", "Reviewers", PullRequestCheckKind.Policy, PullRequestCheckState.Failed, null),
                new PullRequestCheck("b", "Validate", PullRequestCheckKind.Build, PullRequestCheckState.Passed, "2222222"),
            }), "checks are put in a fixed order, by id");
            Assert.That((state.OpenThreads, state.ResolvedThreads), Is.EqualTo((2, 5)));
        });
    }

    [Test]
    public void Parse_ReadsAThreadLineWithItsComments()
    {
        const string line = """
            {"v":1,"type":"pr.thread","pullRequest":{"id":123,"url":"https://example.test/pr/123","title":"Add the thing","sourceBranch":"feature/sample","targetBranch":"main"},"threadId":7,"status":"open","file":"src/Sample.cs","line":42,"commit":"2222222","comments":[{"id":1,"author":"A reviewer","isOwner":false,"at":"2030-01-02T09:01:00Z","text":"Is this needed?"},{"id":2,"author":"The owner","isOwner":true,"at":"2030-01-02T09:02:00Z","text":"Yes."}]}
            """;

        PullRequestThread thread = ((EventLine.Thread)EventLineParser.Parse(line, Pr.T0)).Value;

        Assert.Multiple(() =>
        {
            Assert.That((thread.PullRequest.Id, thread.ThreadId, thread.Status, thread.File, thread.Line, thread.Commit),
                Is.EqualTo((123, 7, PullRequestThreadStatus.Open, "src/Sample.cs", (int?)42, "2222222")));
            Assert.That(thread.Comments, Is.EqualTo(new[]
            {
                new PullRequestComment(1, "A reviewer", false, Pr.T0.AddMinutes(1), "Is this needed?"),
                new PullRequestComment(2, "The owner", true, Pr.T0.AddMinutes(2), "Yes."),
            }));
        });
    }

    [Test]
    public void Parse_ReadsASourceStatusLine()
    {
        EventLine line = EventLineParser.Parse("""{"v":1,"type":"source.status","state":"degraded","message":"The host refused the token."}""", Pr.T0);

        Assert.That(line, Is.EqualTo(new EventLine.Status(EventSourceHealth.Degraded, "The host refused the token.")));
    }

    [Test]
    public void Parse_RoundTripsTheLineTheFixturesWrite()
    {
        PullRequestState state = Pr.State(mergeStatus: PullRequestMergeStatus.Conflicts, checks: [Pr.Build("b1", PullRequestCheckState.Passed), Pr.Policy("p1", PullRequestCheckState.Failed)]);

        PullRequestState read = ((EventLine.State)EventLineParser.Parse(Pr.Line(state), Pr.T0)).Value;

        Assert.That(read.SaysTheSameAs(state), Is.True);
        Assert.That(read.AtUtc, Is.EqualTo(state.AtUtc));
    }

    [TestCase(",\"mergeStatus\":\"clean\"", PullRequestMergeStatus.Clean)]
    [TestCase(",\"mergeStatus\":\"conflicts\"", PullRequestMergeStatus.Conflicts)]
    [TestCase(",\"mergeStatus\":\"unknown\"", PullRequestMergeStatus.Unknown)]
    [TestCase(",\"mergeStatus\":null", PullRequestMergeStatus.Unknown)]
    [TestCase("", PullRequestMergeStatus.Unknown)]
    public void Parse_ReadsTheOptionalMergeStatus(string field, PullRequestMergeStatus expected)
    {
        string line = "{\"v\":1,\"type\":\"pr.state\",\"repo\":\"r\",\"pullRequest\":{\"id\":1,\"url\":\"u\"},\"status\":\"active\"" + field + "}";

        PullRequestState state = ((EventLine.State)EventLineParser.Parse(line, Pr.T0)).Value;

        Assert.That(state.MergeStatus, Is.EqualTo(expected));
    }

    [TestCase("not json at all", "not valid JSON")]
    [TestCase("""{"v":1,"type":"pr.state","repo":"r","pullRequest":{"id":1,"url":"u"},"status":"active","mergeStatus":"queued"}""", "'mergeStatus' is 'queued'")]
    [TestCase("[1,2]", "not a JSON object")]
    [TestCase("""{"type":"pr.state"}""", "version missing is not supported")]
    [TestCase("""{"v":2,"type":"pr.state"}""", "version 2 is not supported")]
    [TestCase("""{"v":1,"type":"pr.review"}""", "the type 'pr.review' is not known")]
    [TestCase("""{"v":1}""", "'type' is missing")]
    [TestCase("""{"v":1,"type":"pr.state","repo":"r","status":"active"}""", "'pullRequest' is missing")]
    [TestCase("""{"v":1,"type":"pr.state","repo":"r","pullRequest":{"id":1,"url":"u"},"status":"open"}""", "'status' is 'open'")]
    [TestCase("""{"v":1,"type":"pr.state","repo":"r","pullRequest":{"id":1,"url":"u"},"status":"active","checks":[{"id":"a","kind":"gate","state":"passed"}]}""", "'kind' is 'gate'")]
    [TestCase("""{"v":1,"type":"source.status","state":"fine"}""", "'state' is 'fine'")]
    [TestCase("", "an empty line")]
    public void Parse_SkipsALineItCannotReadAndSaysWhy(string line, string reason)
    {
        EventLine parsed = EventLineParser.Parse(line, Pr.T0);

        Assert.That(parsed, Is.InstanceOf<EventLine.Skipped>());
        Assert.That(((EventLine.Skipped)parsed).Reason, Does.Contain(reason));
    }

    [Test]
    public void Parse_UsesTheTimeItWasReceivedWhenTheLineCarriesNone()
    {
        const string line = """{"v":1,"type":"pr.state","repo":"r","pullRequest":{"id":1,"url":"u"},"status":"merged"}""";

        PullRequestState state = ((EventLine.State)EventLineParser.Parse(line, Pr.T0.AddHours(1))).Value;

        Assert.That(state.AtUtc, Is.EqualTo(Pr.T0.AddHours(1)));
        Assert.That(state.Checks, Is.Empty);
    }
}
