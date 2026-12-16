using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Theseus.App.Features.Inbox;
using Theseus.App.Features.Proposals;
using Theseus.App.Services;
using Theseus.Core.Abstractions;
using Theseus.Core.Attention;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Inbox;
using Theseus.Core.Launching;
using Theseus.Core.Lineage;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Proposals;
using Theseus.Core.Refresh;
using Theseus.Launcher;
using Theseus.Tests.StandIn;

namespace Theseus.Tests.Proposals;

/// <summary>
/// Proposals end to end over stand-in sessions: the real tool server and tools, proposal service,
/// inbox panel and its proposal rows, mailbox, shipped hook, launch composer and, for a fork, the real
/// lineage split service and launch contributor. Only the board's card list and the terminal are
/// stood in for; every session runs without a window.
/// </summary>
[TestFixture]
[NonParallelizable]
public class ProposalStandInTests
{
    private const string Proposer = "errors-card";
    private const string ProposerTitle = "Review the errors";
    private const string ProposerSession = "6b6b6b6b-1111-4222-8333-444455556666";
    private const string ProposerOpening = "Review the errors from last night.";
    private const string Opening = "Fix the null total in the importer.\nStart with the brief; the failing input is in it.";
    private const string Made = "fix-the-null-total";

    private const string MadeScenario = """
        {"steps":[
          {"type":"call-tool-server","name":"whoami","arguments":{}},
          {"type":"call-tool-server","name":"report_back","arguments":{"text":"Fixed: the total is zero for an empty order."}}
        ]}
        """;

    private StandInBoard _board = null!;
    private McpHttpServer _server = null!;
    private McpHandler _handler = null!;
    private ProposalStore _store = null!;
    private ProposalService _service = null!;
    private LineageStore _lineage = null!;
    private LineageBook _book = null!;
    private SplitService _split = null!;
    private Host _host = null!;
    private InboxPanelViewModel _panel = null!;
    private InboxParticipant _participant = null!;
    private string _brief = null!;

    private StandInSession Session => _board.Session;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");

        _board = new StandInBoard();

        foreach (MessageKindInfo kind in ProposalText.Kinds.Concat(LineageText.Kinds).Concat(InboxMessages.Kinds))
        {
            _board.Kinds.Register(kind);
        }

        string cardsRoot = _board.Paths.CardsRoot;
        CardDataStore data = new(cardsRoot);
        CardLog log = new(cardsRoot);

        _host = new Host(this);
        _lineage = new LineageStore(data, cardsRoot);
        _book = new LineageBook();
        _split = new SplitService(_host, _lineage, _book, new SessionsSeen(_board.Paths.SessionsSeenDirectory),
            sessionId => File.Exists(Session.TranscriptPath(sessionId)), () => DateTimeOffset.UtcNow, StandInSession.DefaultTimeout);

        _store = new ProposalStore(data, cardsRoot);
        _service = new ProposalService(_store, () => _host.Cards, _host, log, _board.Mailbox, _board.Kinds, new SystemClock(), cardsRoot,
            card => Path.Combine(card.WorkingDirectory, $"HANDOFF-{card.Key}.md"));

        WhoAmIFacts facts = new();
        facts.Add(new ProposalWhoAmIFacts(_service));

        _handler = new McpHandler(
            [
                .. ProposalTools.Create(_service, new NoRefresh()),
                new WhoAmITool(new WorkLog(_board.Paths.WorkFile), key => _host.Cards.FirstOrDefault(card => card.Key == key),
                    key => Path.Combine(_board.Paths.WorkstreamsDirectory, $"{key}.json"), facts),
            ],
            sessionId => _host.Cards
                .Where(card => string.Equals(card.LastSessionId, sessionId, StringComparison.OrdinalIgnoreCase))
                .Select(card => new McpSession(sessionId, card.Key, card.Title))
                .FirstOrDefault());
        _server = new McpHttpServer(_handler, FreePort());
        Assert.That(_server.Start(), Is.True, "the tool server could not listen on localhost");

        CardInbox inbox = new(data);
        InboxService inboxService = new(inbox, log, _board.Mailbox, _board.Kinds, new SystemClock(), cardsRoot);

        _panel = new InboxPanelViewModel(inboxService, new NoRefresh(), null);
        InboxGuests guests = new(_panel);
        guests.Add(new ProposalInboxGuest(_store, _service, new NoRefresh(), () => (["Doing"], ["Work"]), _ => { }, _ => { }, _host.Notices.Add));
        _participant = new InboxParticipant(inbox, _panel, new InboxDrawerSectionViewModel(inbox), guests);

        _brief = Path.Combine(Session.Root, "brief.md");
        File.WriteAllText(_brief, "# The null total\nAn empty order gives a null total.");
    }

    [TearDown]
    public async Task TearDown()
    {
        _board?.Dispose();

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }
    }

    [Test]
    public async Task Propose_AFreshCardIsApprovedInTheInboxStartedWithTheProposersOpeningAndReportsBack()
    {
        StandInLaunch proposer = await StartProposerAsync("fresh");
        string id = (string)ToolResult(ProposerSession, "propose_card")["id"]!;

        ProposalRowViewModel row = await InboxRowAsync();
        Assert.That((_panel.OpenCount, row.Id, row.Title, row.IsFork), Is.EqualTo((1, id, "Fix the null total", false)));

        await BusyAsync(ProposerSession, "Carry on with the errors.");
        await row.ApproveCommand.ExecuteAsync(null);
        Assert.That(row.Failure, Is.Empty);
        Assert.That(_host.Notices, Is.Empty);

        JsonObject approval = await MidTurnAsync(ProposerSession, "was approved");
        string madeSession = _host.Card(Made).LastSessionId!;
        await TurnsEndedAsync(madeSession, 1);

        JsonObject who = ToolResult(madeSession, "whoami");
        JsonObject facts = who["madeFromProposal"]!.AsObject();
        JsonObject launch = Session.Received(madeSession).First(line => (string?)line["kind"] == "launch");

        Assert.Multiple(() =>
        {
            Assert.That((string?)approval["event"], Is.EqualTo(HookEvents.PostToolUse), "the proposer is told between two tool calls of a turn");
            Assert.That((string?)approval["text"], Does.EndWith(
                $"Proposal {id} (\"Fix the null total\") was approved: it is now card \"Fix the null total\" ({Made})."));
            Assert.That(_host.Created.Single(), Is.EqualTo(new ProposedCard("Fix the null total", Opening, Session.WorkingDirectory,
                _host.Card(Proposer).AddDirectories, "Doing", "Work", "ABC-123")));
            Assert.That(_host.FreshStarts, Is.EqualTo(new[] { Made }));
            Assert.That((bool?)launch["forkSession"], Is.False);
            Assert.That(Prompts(madeSession), Is.EqualTo(new[] { Opening }), "the new session opens with the proposer's words and nothing else");
            Assert.That(((string?)who["workstream"], (string?)facts["id"], (string?)facts["proposedBy"]!["card"], (string?)facts["proposedBy"]!["title"]),
                Is.EqualTo((Made, id, Proposer, ProposerTitle)));
            Assert.That(((string?)facts["brief"], (string?)facts["reportAsked"]), Is.EqualTo((_brief, (string?)"The commit and what you found.")));
            Assert.That(facts["doneCriteria"]!.AsArray().Select(line => (string?)line), Is.EqualTo(new[] { "The importer test passes." }));
            Assert.That(_host.Linked, Is.EqualTo(new[] { (Proposer, Made) }), "the proposer asked to wait for it");
        });

        await TurnsEndedAsync(ProposerSession, 2);
        await BusyAsync(ProposerSession, "Carry on again.");
        Session.SendPrompt(madeSession, "Report what you found.");
        await TurnsEndedAsync(madeSession, 2);

        JsonObject report = await MidTurnAsync(ProposerSession, "Report from card");
        Proposal stored = (await _store.ReadAsync(Proposer, CancellationToken.None)).Proposals.Single();

        Assert.Multiple(() =>
        {
            Assert.That((string?)report["event"], Is.EqualTo(HookEvents.PostToolUse));
            Assert.That((string?)report["text"], Does.EndWith(
                $"Report from card \"Fix the null total\" ({Made}) on proposal {id}: Fixed: the total is zero for an empty order."));
            Assert.That((stored.State, stored.MadeCardKey, stored.Report?.Text, stored.Report?.FromSessionId),
                Is.EqualTo((ProposalState.Approved, (string?)Made, (string?)"Fixed: the total is zero for an empty order.", (string?)madeSession)));
            Assert.That(_panel.OpenCount, Is.Zero);
        });

        await ExitAsync(proposer, ProposerSession);
        await ExitAsync(_host.Launches[Made], madeSession);
    }

    [Test]
    public async Task Propose_AForkIsStartedThroughTheLineageSplitOpeningWithTheProposersWordsAndReportsBack()
    {
        StandInLaunch proposer = await StartProposerAsync("fork");
        string id = (string)ToolResult(ProposerSession, "propose_card")["id"]!;

        ProposalRowViewModel row = await InboxRowAsync();
        Assert.That(row.IsFork, Is.True);

        await BusyAsync(ProposerSession, "Carry on with the errors.");
        await row.ApproveCommand.ExecuteAsync(null);
        Assert.That(row.Failure, Is.Empty);
        Assert.That(_host.Notices, Is.Empty);

        JsonObject approval = await MidTurnAsync(ProposerSession, "was approved");
        string madeSession = _host.Card(Made).LastSessionId!;
        await TurnsEndedAsync(madeSession, 1);

        ForkOrigin origin = (await _lineage.ReadAsync(Made, CancellationToken.None)).Origin!;
        IReadOnlyList<ForkChild> forks = (await _lineage.ReadAsync(Proposer, CancellationToken.None)).Children;
        JsonObject launch = Session.Received(madeSession).First(line => (string?)line["kind"] == "launch");
        JsonObject facts = ToolResult(madeSession, "whoami")["madeFromProposal"]!.AsObject();

        Assert.Multiple(() =>
        {
            Assert.That((string?)approval["event"], Is.EqualTo(HookEvents.PostToolUse));
            Assert.That(_host.ForkStarts, Is.EqualTo(new[] { (Made, ProposerSession) }), "the fork is started by the lineage split service");
            Assert.That(_host.FreshStarts, Is.Empty);
            Assert.That((bool?)launch["forkSession"], Is.True);
            Assert.That((string?)launch["resume"], Is.EqualTo(ProposerSession));
            Assert.That(File.ReadAllText(Session.TranscriptPath(madeSession)), Does.Contain(ProposerOpening), "the fork has the proposer's conversation");
            Assert.That(Prompts(madeSession), Is.EqualTo(new[] { Opening }), "the fork opens with the proposer's words and nothing else");
            Assert.That((origin.ParentKey, origin.ParentSessionId, origin.State, origin.SeenSessionId),
                Is.EqualTo((Proposer, ProposerSession, ForkState.Started, (string?)madeSession)));
            Assert.That(forks.Select(child => child.Key), Is.EqualTo(new[] { Made }));
            Assert.That(((string?)facts["id"], (string?)facts["proposedBy"]!["card"]), Is.EqualTo((id, (string?)Proposer)));
        });

        await TurnsEndedAsync(ProposerSession, 2);
        await BusyAsync(ProposerSession, "Carry on again.");
        Session.SendPrompt(madeSession, "Report what you found.");
        await TurnsEndedAsync(madeSession, 2);

        JsonObject report = await MidTurnAsync(ProposerSession, "Report from card");

        Assert.That((string?)report["text"], Does.EndWith(
            $"Report from card \"Fix the null total\" ({Made}) on proposal {id}: Fixed: the total is zero for an empty order."));

        await ExitAsync(proposer, ProposerSession);
        await ExitAsync(_host.Launches[Made], madeSession);
    }

    [Test]
    public async Task Propose_RejectedWithANoteReachesTheProposerAndMakesNoCard()
    {
        StandInLaunch proposer = await StartProposerAsync("fresh");
        string id = (string)ToolResult(ProposerSession, "propose_card")["id"]!;

        ProposalRowViewModel row = await InboxRowAsync();
        row.Note = "Already fixed on the main branch.";

        await BusyAsync(ProposerSession, "Carry on with the errors.");
        await row.RejectCommand.ExecuteAsync(null);
        JsonObject rejection = await MidTurnAsync(ProposerSession, "was rejected");

        Assert.Multiple(() =>
        {
            Assert.That(row.Failure, Is.Empty);
            Assert.That((string?)rejection["event"], Is.EqualTo(HookEvents.PostToolUse));
            Assert.That((string?)rejection["text"], Does.EndWith(
                $"Proposal {id} (\"Fix the null total\") was rejected. Note: Already fixed on the main branch."));
            Assert.That(_host.Cards.Select(card => card.Key), Is.EqualTo(new[] { Proposer }));
            Assert.That(_host.Launches.Keys, Is.EqualTo(new[] { Proposer }));
            Assert.That(_panel.OpenCount, Is.Zero);
        });

        await ExitAsync(proposer, ProposerSession);
    }

    private async Task<StandInLaunch> StartProposerAsync(string kind)
    {
        JsonObject arguments = new()
        {
            ["title"] = "Fix the null total",
            ["opening"] = Opening,
            ["brief"] = _brief,
            ["done_criteria"] = new JsonArray("The importer test passes."),
            ["kind"] = kind,
            ["issue"] = "ABC-123",
            ["wait_for_it"] = true,
            ["report_back"] = "The commit and what you found.",
        };
        JsonObject held = new()
        {
            ["type"] = "turn",
            ["tools"] = new JsonArray(new JsonObject
            {
                ["name"] = "Bash", ["input"] = new JsonObject { ["command"] = "make" }, ["holdUntilRelease"] = true,
            }),
        };
        JsonObject scenario = new()
        {
            ["steps"] = new JsonArray(
                new JsonObject { ["type"] = "call-tool-server", ["name"] = "propose_card", ["arguments"] = arguments },
                held.DeepClone(),
                held.DeepClone()),
        };

        Workstream card = _host.Add(new Workstream(Proposer, ProposerTitle, "#208DD7", false, Session.WorkingDirectory, [], "Carry on.", 0, "Doing",
            false, false, false, ProposerSession, [], null, DateTimeOffset.UtcNow)
        {
            Area = "Work",
        });
        StandInLaunch launch = _host.Launch(card, ProposerSession, ProposerOpening, scenario.ToJsonString(), forkFrom: null);

        await launch.Reporter.Started.Task.WaitAsync(StandInSession.DefaultTimeout);
        await TurnsEndedAsync(ProposerSession, 1);

        return launch;
    }

    /// <summary>Runs the inbox's refresh participant, the way a refresh does, and returns the one proposal row it shows.</summary>
    private async Task<ProposalRowViewModel> InboxRowAsync()
    {
        Action<IBoardSurface> apply = await _participant.GatherAsync(new BoardSnapshot(_host.Cards, [], DateTimeOffset.UtcNow), CancellationToken.None);
        Badges badges = new();

        apply(badges);

        Assert.That(badges.Waiting[Proposer], Is.EqualTo(new InboxBadge(1)), "the proposal counts in the proposer's inbox badge");

        return _panel.Guests.Single().Rows.OfType<ProposalRowViewModel>().Single();
    }

    /// <summary>Types a prompt whose turn holds a tool call open, so the session is working when the board acts.</summary>
    private async Task BusyAsync(string sessionId, string prompt)
    {
        Session.SendPrompt(sessionId, prompt);
        await Session.WaitForReceivedAsync(sessionId, $"the prompt '{prompt}'",
            line => (string?)line["kind"] == "prompt" && (string?)line["text"] == prompt);
        await Session.WaitForStatusAsync(sessionId, "busy");
    }

    /// <summary>Lets the held tool call finish and returns the message the hook handed over after it.</summary>
    private async Task<JsonObject> MidTurnAsync(string sessionId, string containing)
    {
        Session.SendRelease(sessionId);

        return await Session.WaitForReceivedAsync(sessionId, $"a message containing '{containing}' as hook context",
            line => (string?)line["kind"] == "hook-context" && ((string?)line["text"] ?? string.Empty).Contains(containing, StringComparison.Ordinal));
    }

    private async Task TurnsEndedAsync(string sessionId, int stops)
    {
        await Session.WaitForAsync($"{stops} turn end(s) of {sessionId}", () =>
            Session.HookRuns(sessionId).Count(line => (string?)line["event"] == HookEvents.Stop) >= stops ? new object() : null);
        await Session.WaitForStatusAsync(sessionId, "idle");
    }

    private async Task ExitAsync(StandInLaunch launch, string sessionId)
    {
        Session.SendExit(sessionId);

        Assert.That((await launch.ResultAsync()).ExitCode, Is.Zero, $"{sessionId} exits cleanly");
    }

    private string?[] Prompts(string sessionId) =>
        [.. Session.Received(sessionId).Where(line => (string?)line["kind"] == "prompt").Select(line => (string?)line["text"])];

    private JsonObject ToolResult(string sessionId, string tool)
    {
        JsonObject line = Session.Received(sessionId)
            .First(received => (string?)received["kind"] == "tool-server-result" && (string?)received["tool"] == tool);
        JsonNode result = line["result"]!;

        Assert.That((bool?)result["isError"], Is.False, result.ToJsonString());

        return (JsonObject)JsonNode.Parse((string)result["content"]![0]!["text"]!)!;
    }

    private static int FreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }

    /// <summary>
    /// The board's side over stand-ins: cards are kept in memory; a fresh start is composed the way the
    /// launch coordinator composes a first run with no standing preamble, and a fork is handed to the
    /// real split service, whose launch is composed with an empty fork opening plus what the lineage
    /// contributor adds.
    /// </summary>
    private sealed class Host(ProposalStandInTests test) : IProposalHost, ISplitHost
    {
        private readonly List<Workstream> _cards = [];
        private readonly Lock _gate = new();

        public string? Impediment => null;

        public IReadOnlyList<Workstream> Cards
        {
            get
            {
                lock (_gate)
                {
                    return [.. _cards];
                }
            }
        }

        public Dictionary<string, StandInLaunch> Launches { get; } = [];

        public List<ProposedCard> Created { get; } = [];

        public List<(string Proposer, string Made)> Linked { get; } = [];

        public List<string> FreshStarts { get; } = [];

        public List<(string Card, string ParentSession)> ForkStarts { get; } = [];

        public List<string> Notices { get; } = [];

        public Workstream Card(string key) => Cards.Single(card => card.Key == key);

        public Workstream Add(Workstream card)
        {
            lock (_gate)
            {
                _cards.RemoveAll(known => known.Key == card.Key);
                _cards.Add(card);
            }

            test._book.SetCards(Cards);

            return card;
        }

        public Task<Workstream> CreateCardAsync(ProposedCard card, CancellationToken cancellationToken)
        {
            Created.Add(card);

            return Task.FromResult(Add(new Workstream(WorkstreamKey.Unique(card.Title, [.. Cards.Select(known => known.Key)]), card.Title, "#3A7D44",
                false, card.WorkingDirectory, card.AddDirectories, card.Opening, 0, card.Stage ?? string.Empty, false, false, false, null,
                card.Issue is { } issue ? [issue] : [], null, DateTimeOffset.UtcNow)
            {
                Area = card.Area,
            }));
        }

        public Task<Workstream> CreateCardAsync(ForkCardRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException("A proposal's card is made before the split service is asked to fork it.");

        public Task<string?> LinkAsync(Proposal proposal, Workstream proposer, Workstream made, CancellationToken cancellationToken)
        {
            Linked.Add((proposer.Key, made.Key));

            return Task.FromResult<string?>(null);
        }

        public async Task<string?> StartFreshAsync(Workstream made, CancellationToken cancellationToken)
        {
            string sessionId = new SessionIdFactory().Create();
            StandInLaunch launch = Launch(made, sessionId, SessionOpening.For(null, null, made, hasHistory: false, "unused", handoffExists: false),
                MadeScenario, forkFrom: null);

            FreshStarts.Add(made.Key);
            Add(made with { LastSessionId = sessionId });
            await launch.Reporter.Started.Task.WaitAsync(StandInSession.DefaultTimeout, cancellationToken);

            return null;
        }

        public async Task<string?> StartForkAsync(Workstream proposer, Workstream made, string opening, CancellationToken cancellationToken)
        {
            SplitChildOutcome outcome = await test._split.ForkCardAsync(proposer.Key, made, opening, cancellationToken);

            return outcome.State == ForkState.Started ? null : outcome.Describe();
        }

        public Task<ForkStart> StartForkAsync(Workstream child, string parentSessionId, CancellationToken cancellationToken)
        {
            string sessionId = new SessionIdFactory().Create();
            StandInLaunch launch = Launch(child, sessionId, SessionOpening.ForFork(child, "unused"), MadeScenario, parentSessionId);

            ForkStarts.Add((child.Key, parentSessionId));
            Add(child with { LastSessionId = sessionId });

            return Task.FromResult(new ForkStart(sessionId, launch.LaunchId, null));
        }

        public Task<string?> FailureOfAsync(ForkStart start, CancellationToken cancellationToken)
        {
            StandInLaunch launch = Launches.Values.Single(candidate => candidate.LaunchId == start.LaunchId);

            return Task.FromResult(launch.Run.IsCompleted ? launch.Run.Result.Failure ?? $"The session exited with code {launch.Run.Result.ExitCode}." : null);
        }

        public StandInLaunch Launch(Workstream card, string sessionId, string prompt, string scenario, string? forkFrom)
        {
            string scenarioPath = Path.Combine(test.Session.Root, $"scenario-{sessionId}.json");
            File.WriteAllText(scenarioPath, scenario);

            LaunchSpec drafted = new(sessionId, LaunchMode.FirstRun, StandInSession.Executable, card.WorkingDirectory, card.Title, prompt, [])
            {
                ForkFromSessionId = forkFrom,
            };
            LaunchSpec spec = test._board.Composer.Compose(new LaunchDraft(drafted, card.Key, StandInBoard.NewLaunchId()),
                [new Variables(test.Session.ClaudeHome, scenarioPath), new LineageLaunchContributor(test._book)]) with
            {
                McpConfig = TheseusMcp.ConfigJson(test._server.Port, sessionId),
                AllowedTools = TheseusMcp.AllowedToolsFor(test._handler.ToolNames),
            };

            StandInLaunch launch = test._board.Start(spec);
            Launches[card.Key] = launch;

            return launch;
        }
    }

    private sealed class Variables(string claudeHome, string scenarioPath) : ILaunchContributor
    {
        public void Contribute(LaunchDraft draft)
        {
            draft.Environment["THESEUS_CLAUDE_HOME"] = claudeHome;
            draft.Environment["THESEUS_STANDIN_SCENARIO"] = scenarioPath;
        }
    }

    private sealed class Badges : IBoardSurface
    {
        public Dictionary<string, object> Waiting { get; } = [];

        public void SetFacet(string cardKey, CardFacet facet) => Waiting[cardKey] = facet.ViewModel;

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
}
