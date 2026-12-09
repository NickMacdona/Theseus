using System.Text.Json.Nodes;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Launching;
using Theseus.Core.Streams;
using Theseus.Tests.Streams;

namespace Theseus.Tests.StandIn;

/// <summary>A card with a stream, launched through the board's composer into the stand-in session.</summary>
[TestFixture]
[NonParallelizable]
public class StreamStandInTests
{
    private const string SessionId = "5c5c5c5c-1111-4222-8333-444455556666";
    private const string Branch = "sample/sample-card";

    private StandInBoard _board = null!;
    private GitSandbox _git = null!;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");
        _board = new StandInBoard();
        _git = new GitSandbox();
    }

    [TearDown]
    public void TearDown()
    {
        _board?.Dispose();
        _git?.Dispose();
    }

    [Test]
    public async Task Launch_OfACardWithAStreamGivesTheSessionItsWorktreesBranchTicketAndFacts()
    {
        _git.CreateRepo("sample-repo");
        _git.CreateRepo("other-repo");
        string cards = Path.Combine(_git.Root, "cards");
        StreamSetup.Ready setup = new(_git.Worktrees, _git.Clones, "sample/", ["main"], _git.Executable);
        StreamService service = new(setup, _git.Runner, new CardDataStore(cards), new CardLog(cards), new StreamBook(), () => DateTimeOffset.UtcNow);
        Workstream card = new(StandInBoard.Card, "Sample card", "#208DD7", false, _board.Session.WorkingDirectory, [], "Carry on.", 0,
            "Doing", false, false, false, "0d0d0d0d-1111-4222-8333-444455556666", ["SAMPLE-42"], null, DateTimeOffset.UtcNow);
        service.Book.SetCards([card]);
        await service.LoadStreamsAsync(CancellationToken.None);

        PrepareOutcome prepared = await service.SaveAsync(card, Branch, ["sample-repo", "other-repo"], CancellationToken.None);
        Assert.That(prepared.Problems, Is.Empty);

        string first = StreamPaths.Worktree(_git.Worktrees, StandInBoard.Card, "sample-repo");
        string second = StreamPaths.Worktree(_git.Worktrees, StandInBoard.Card, "other-repo");
        StreamLaunchContributor contributor = new(setup, service.Book);

        _board.Workstream = card;
        _board.Session.WriteScenario("""{"steps":[{"type":"turn","tools":[]}]}""");
        await _board.LaunchAsync(SessionId, "Begin the work.", contributors: contributor);
        await _board.Session.WaitForHookAsync(SessionId, "the end of the opening turn", line => (string?)line["event"] == "Stop");

        IReadOnlyList<JsonObject> received = [.. _board.Session.Received(SessionId)];
        JsonObject launch = received.Single(line => (string?)line["kind"] == "launch");
        Dictionary<string, string?> environment = received
            .Where(line => (string?)line["kind"] == "environment")
            .ToDictionary(line => (string)line["name"]!, line => (string?)line["value"]);
        string prompt = (string)received.First(line => (string?)line["kind"] == "prompt")["text"]!;

        Assert.Multiple(() =>
        {
            Assert.That(launch["addDirectories"]!.AsArray().Select(node => (string?)node), Is.EqualTo(new[] { first, second }));
            Assert.That((string?)launch["cwd"], Is.EqualTo(_board.Session.WorkingDirectory), "a card that has a session keeps its folder");
            Assert.That(environment["THESEUS_BRANCH"], Is.EqualTo(Branch));
            Assert.That(environment["THESEUS_TICKET"], Is.EqualTo("SAMPLE-42"));
            Assert.That(prompt, Does.Contain($"Branch: {Branch}. Worktrees: sample-repo at {first}; other-repo at {second}."));
            Assert.That(_git.CurrentBranch(first), Is.EqualTo(Branch));
            Assert.That(_git.CurrentBranch(second), Is.EqualTo(Branch));
        });
    }

    [Test]
    public async Task Launch_OfACardWhoseWorktreesWereNeverMadeMakesThemFirstAndThenStartsInOneGo()
    {
        _git.CreateRepo("sample-repo");
        _git.CreateRepo("other-repo");
        string cards = Path.Combine(_git.Root, "cards");
        string first = StreamPaths.Worktree(_git.Worktrees, StandInBoard.Card, "sample-repo");
        string second = StreamPaths.Worktree(_git.Worktrees, StandInBoard.Card, "other-repo");
        CardDataStore data = new(cards);
        await data.WriteAsync(StandInBoard.Card, CardStream.Section,
            new CardStream(Branch, [new StreamRepo("sample-repo", null, first), new StreamRepo("other-repo", null, second)]), CancellationToken.None);
        StreamSetup.Ready setup = new(_git.Worktrees, _git.Clones, "sample/", ["main"], _git.Executable);
        StreamService service = new(setup, _git.Runner, data, new CardLog(cards), new StreamBook(), () => DateTimeOffset.UtcNow);
        Workstream card = new(StandInBoard.Card, "Sample card", "#208DD7", false, _board.Session.WorkingDirectory, [], "Carry on.", 0,
            "Doing", false, false, false, "0d0d0d0d-1111-4222-8333-444455556666", ["SAMPLE-42"], null, DateTimeOffset.UtcNow);
        bool madeBefore = Directory.Exists(first) || Directory.Exists(second);

        string? refusal = await LaunchPreparers.PrepareAsync([new StreamLaunchPreparer(service)], card, CancellationToken.None);

        _board.Workstream = card;
        _board.Session.WriteScenario("""{"steps":[{"type":"turn","tools":[]}]}""");
        await _board.LaunchAsync(SessionId, "Begin the work.", contributors: new StreamLaunchContributor(setup, service.Book));
        await _board.Session.WaitForHookAsync(SessionId, "the end of the opening turn", line => (string?)line["event"] == "Stop");

        JsonObject launch = _board.Session.Received(SessionId).Single(line => (string?)line["kind"] == "launch");

        Assert.Multiple(() =>
        {
            Assert.That(madeBefore, Is.False);
            Assert.That(refusal, Is.Null);
            Assert.That(launch["addDirectories"]!.AsArray().Select(node => (string?)node), Is.EqualTo(new[] { first, second }));
            Assert.That(_git.CurrentBranch(first), Is.EqualTo(Branch));
            Assert.That(_git.CurrentBranch(second), Is.EqualTo(Branch));
        });
    }

    [Test]
    public async Task Prepare_RefusesWithWhatGitSaidWhenAWorktreeIsOnAnotherBranchAndLeavesItThere()
    {
        _git.CreateRepo("sample-repo");
        string cards = Path.Combine(_git.Root, "cards");
        StreamSetup.Ready setup = new(_git.Worktrees, _git.Clones, "sample/", ["main"], _git.Executable);
        StreamService service = new(setup, _git.Runner, new CardDataStore(cards), new CardLog(cards), new StreamBook(), () => DateTimeOffset.UtcNow);
        Workstream card = new(StandInBoard.Card, "Sample card", "#208DD7", false, _board.Session.WorkingDirectory, [], "Carry on.", 0,
            "Doing", false, false, false, null, [], null, DateTimeOffset.UtcNow);
        service.Book.SetCards([card]);
        await service.LoadStreamsAsync(CancellationToken.None);
        await service.SaveAsync(card, Branch, ["sample-repo"], CancellationToken.None);
        string worktree = StreamPaths.Worktree(_git.Worktrees, StandInBoard.Card, "sample-repo");
        _git.Git(worktree, "checkout", "-b", "sample/someone-else");

        string? refusal = await LaunchPreparers.PrepareAsync([new StreamLaunchPreparer(service)], card, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(refusal, Does.StartWith($"The worktrees of {StandInBoard.Card} on {Branch} are not ready: ").And.Contain("sample/someone-else"));
            Assert.That(_git.CurrentBranch(worktree), Is.EqualTo("sample/someone-else"));
        });
    }
}
