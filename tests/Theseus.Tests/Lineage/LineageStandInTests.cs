using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Theseus.App.Services;
using Theseus.Core.Attention;
using Theseus.Core.Cards;
using Theseus.Core.Domain;
using Theseus.Core.Launching;
using Theseus.Core.Lineage;
using Theseus.Core.Mailbox;
using Theseus.Core.Mcp;
using Theseus.Core.Notes;
using Theseus.Core.Transcripts;
using Theseus.Launcher;
using Theseus.Tests.StandIn;

namespace Theseus.Tests.Lineage;

/// <summary>
/// A split end to end over stand-in sessions: the real split service, launch composer and
/// contributor, launcher runner, shipped hook, mailbox, tool server and transcript follower. Only
/// the board's card list and the terminal are stood in for; every session runs without a window.
/// </summary>
[TestFixture]
[NonParallelizable]
public class LineageStandInTests
{
    private const string ParentKey = "design-card";
    private const string ParentTitle = "Design the importer";
    private const string ParentSession = "5a5a5a5a-1111-4222-8333-444455556666";
    private const string MissingSession = "0d0d0d0d-1111-4222-8333-444455556666";
    private const string ParentOpening = "Opening words of the parent.";

    private const string ParentScenario = """{"steps":[{"type":"turn","tools":[]},{"type":"turn","tools":[]},{"type":"compact","trigger":"manual"}]}""";
    private const string ForkScenario = """{"steps":[{"type":"call-tool-server","name":"whoami","arguments":{}}]}""";

    private StandInBoard _board = null!;
    private McpHttpServer _server = null!;
    private McpHandler _handler = null!;
    private LineageStore _store = null!;
    private LineageBook _book = null!;
    private LineageService _service = null!;
    private TranscriptFollower _follower = null!;
    private StandInSplitHost _host = null!;
    private SplitService _split = null!;

    private StandInSession Session => _board.Session;

    [SetUp]
    public void SetUp()
    {
        Assume.That(File.Exists(StandInSession.HookExecutable), $"the hook was not built at {StandInSession.HookExecutable}");

        _board = new StandInBoard();

        foreach (MessageKindInfo kind in LineageText.Kinds)
        {
            _board.Kinds.Register(kind);
        }

        _store = new LineageStore(new CardDataStore(_board.Paths.CardsRoot), _board.Paths.CardsRoot);
        _book = new LineageBook();
        _service = new LineageService(_store, _book, _board.Mailbox, _board.Kinds, new LineageSettings(), () => DateTimeOffset.UtcNow, _ => null);

        _follower = new TranscriptFollower(_board.Paths, Path.Combine(Session.Root, "lineage-offsets.json"));
        _follower.Subscribe(new LineageObserver(_store, _book, _ => null));

        _host = new StandInSplitHost(this);
        _handler = new McpHandler(
            [new WhoAmITool(new WorkLog(_board.Paths.WorkFile), key => _host.Cards.FirstOrDefault(card => card.Key == key),
                key => Path.Combine(_board.Paths.WorkstreamsDirectory, $"{key}.json")), new LineageTool(_store, new BoardCardDirectory(() => _host.Cards, () => Session.ReadRegistry().Live))],
            sessionId => _host.Cards
                .Where(card => string.Equals(card.LastSessionId, sessionId, StringComparison.OrdinalIgnoreCase))
                .Select(card => new McpSession(sessionId, card.Key, card.Title))
                .FirstOrDefault());
        _server = new McpHttpServer(_handler, FreePort());
        Assert.That(_server.Start(), Is.True, "the tool server could not listen on localhost");

        _split = new SplitService(_host, _store, _book, new SessionsSeen(_board.Paths.SessionsSeenDirectory),
            sessionId => File.Exists(Session.TranscriptPath(sessionId)), () => DateTimeOffset.UtcNow, StandInSession.DefaultTimeout);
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
    public async Task Split_StartsTwoForksThatKnowWhoTheyAreAndTellsThemOnceWhenTheParentCompacts()
    {
        Workstream parent = _host.Add(Card(ParentKey, ParentTitle, ParentSession));
        StandInLaunch parentLaunch = _host.Launch(parent, ParentSession, ParentOpening, ParentScenario, forkFrom: null);
        await parentLaunch.Reporter.Started.Task.WaitAsync(StandInSession.DefaultTimeout);
        await TurnsEndedAsync(ParentSession, 1);
        await PumpAsync();

        SplitOutcome outcome = await _split.SplitAsync(ParentKey,
            [new SplitChild("Importer fork", "You own the importer. Start with its tests."), new SplitChild("Exporter fork", "You own the exporter.")],
            null, CancellationToken.None);

        Assert.That(outcome.Children.Select(child => (child.CardKey, child.State)),
            Is.EqualTo(new[] { ((string?)"importer-fork", ForkState.Started), ((string?)"exporter-fork", ForkState.Started) }), Describe(outcome));
        Assert.That(_host.Starts, Is.EqualTo(new[] { "importer-fork", "exporter-fork" }));
        Assert.That(_host.StartedBeforeTheNext, Is.True, "the first fork's session start was seen before the second was launched");

        foreach ((string key, string title, string role) in new[]
                 {
                     ("importer-fork", "Importer fork", "You own the importer. Start with its tests."),
                     ("exporter-fork", "Exporter fork", "You own the exporter."),
                 })
        {
            string forkSession = _host.Card(key).LastSessionId!;
            await TurnsEndedAsync(forkSession, 1);

            ForkOrigin origin = (await _store.ReadAsync(key, CancellationToken.None)).Origin!;
            SessionSeen receipt = new SessionsSeen(_board.Paths.SessionsSeenDirectory).Find(origin.LaunchId)!;
            IReadOnlyList<JsonObject> received = Session.Received(forkSession);
            Dictionary<string, string?> variables = received.Where(line => (string?)line["kind"] == "environment")
                .ToDictionary(line => (string)line["name"]!, line => (string?)line["value"]);
            JsonObject who = ToolResult(forkSession, 1);
            string transcript = File.ReadAllText(Session.TranscriptPath(forkSession));

            Assert.Multiple(() =>
            {
                Assert.That(transcript, Does.Contain(ParentOpening), $"{key} starts with its parent's conversation");
                Assert.That((bool?)received.First(line => (string?)line["kind"] == "launch")["forkSession"], Is.True);
                Assert.That(received.Where(line => (string?)line["kind"] == "prompt").Select(line => (string?)line["text"]), Is.EqualTo(new[]
                {
                    $"You are now card \"{title}\" ({key}), a fork of card \"{ParentTitle}\" ({ParentKey}) made at {LineageText.Time(origin.ForkedUtc)}. {role}",
                }));
                Assert.That((variables["THESEUS_CARD"], variables["THESEUS_ROLE"]), Is.EqualTo(((string?)key, (string?)title)));
                Assert.That(((string?)who["workstream"], (string?)who["title"], (string?)who["sessionId"]), Is.EqualTo((key, title, forkSession)),
                    "whoami answers from the board with the card the fork is now");
                Assert.That((origin.State, origin.MintedSessionId, origin.SeenSessionId), Is.EqualTo((ForkState.Started, (string?)forkSession, (string?)forkSession)));
                Assert.That((receipt.SessionId, receipt.CardKey), Is.EqualTo((forkSession, key)), "the minted id is confirmed by the hook's receipt");
                Assert.That((origin.ParentKey, origin.ParentSessionId, origin.ParentTurnsAtFork), Is.EqualTo((ParentKey, ParentSession, 1)));
            });
        }

        Assert.That((await _store.ReadAsync(ParentKey, CancellationToken.None)).Children.Select(child => child.Key),
            Is.EqualTo(new[] { "importer-fork", "exporter-fork" }));
        Assert.That(File.ReadAllText(Session.TranscriptPath(ParentSession)), Does.Not.Contain("You are now card"));

        Session.SendPrompt(ParentSession, "Tidy up and compact.");
        await Session.WaitForReceivedAsync(ParentSession, "the compaction", line => (string?)line["kind"] == "compact");
        Checkpoint checkpoint = await Session.WaitForAsync("the parent's compaction to be recorded as a checkpoint with its summary", () =>
        {
            PumpAsync().GetAwaiter().GetResult();

            return _book.Lineage(ParentKey).Checkpoints.FirstOrDefault(candidate => candidate.SummaryPath is not null);
        });

        int told = await _service.TellForksOfNewCheckpointsAsync(CancellationToken.None);
        int toldAgain = await _service.TellForksOfNewCheckpointsAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((checkpoint.Kind, checkpoint.Trigger, checkpoint.PreTokens, checkpoint.PostTokens),
                Is.EqualTo((CheckpointKind.Compaction, (string?)"manual", (long?)150_000, (long?)9_000)));
            Assert.That(checkpoint.Turns, Is.EqualTo(2));
            Assert.That(File.ReadAllText(checkpoint.SummaryPath!), Is.EqualTo("Summary of the conversation so far."));
            Assert.That((told, toldAgain), Is.EqualTo((2, 0)));
        });

        foreach (string key in new[] { "importer-fork", "exporter-fork" })
        {
            string forkSession = _host.Card(key).LastSessionId!;

            Session.SendPrompt(forkSession, "Carry on.");
            await TurnsEndedAsync(forkSession, 2);

            List<string?> contexts = [.. Session.Received(forkSession)
                .Where(line => (string?)line["kind"] == "hook-context" && ((string?)line["text"] ?? string.Empty).Contains("recorded checkpoint", StringComparison.Ordinal))
                .Select(line => (string?)line["text"])];

            Assert.That(contexts, Has.Count.EqualTo(1), $"{key} is told once");
            Assert.That(contexts[0], Does.Match(@"^\[board:[0-9a-f]+\] Parent card ""Design the importer"" \(design-card\) recorded checkpoint ""Compaction \(manual\) .* UTC"" at .* UTC, 1 turn after this card was forked from it\. Summary: "),
                contexts[0]);
            Assert.That(contexts[0], Does.EndWith($"Summary: {checkpoint.SummaryPath}."));
        }

        await ExitAsync(parentLaunch, ParentSession);

        foreach (string key in new[] { "importer-fork", "exporter-fork" })
        {
            await ExitAsync(_host.Launches[key], _host.Card(key).LastSessionId!);
        }
    }

    [Test]
    public async Task Split_ReportsAForkOfAMissingSessionAsFailedKeepsItsCardAndStillStartsTheOther()
    {
        Workstream parent = _host.Add(Card(ParentKey, ParentTitle, ParentSession));
        StandInLaunch parentLaunch = _host.Launch(parent, ParentSession, ParentOpening, ParentScenario, forkFrom: null);
        await parentLaunch.Reporter.Started.Task.WaitAsync(StandInSession.DefaultTimeout);
        await TurnsEndedAsync(ParentSession, 1);

        _host.ForkInstead["broken-fork"] = MissingSession;

        SplitOutcome outcome = await _split.SplitAsync(ParentKey,
            [new SplitChild("Broken fork", "You own the importer."), new SplitChild("Working fork", "You own the exporter.")],
            null, CancellationToken.None);

        ForkOrigin broken = (await _store.ReadAsync("broken-fork", CancellationToken.None)).Origin!;
        string workingSession = _host.Card("working-fork").LastSessionId!;
        await TurnsEndedAsync(workingSession, 1);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Children.Select(child => (child.CardKey, child.State)),
                Is.EqualTo(new[] { ((string?)"broken-fork", ForkState.Failed), ((string?)"working-fork", ForkState.Started) }), Describe(outcome));
            Assert.That(broken.State, Is.EqualTo(ForkState.Failed));
            Assert.That(broken.Detail, Does.Contain(MissingSession), "the card is marked with the launcher's own reason");
            Assert.That(_host.Cards.Select(card => card.Key), Does.Contain("broken-fork"), "the failed fork's card stays");
            Assert.That(File.Exists(Session.TranscriptPath(_host.Card("broken-fork").LastSessionId!)), Is.False);
            Assert.That(_host.Launches["broken-fork"].Reporter.Reminted, Is.Empty, "a failed fork never becomes a fresh session");
            Assert.That(File.ReadAllText(Session.TranscriptPath(workingSession)), Does.Contain(ParentOpening));
        });

        await ExitAsync(parentLaunch, ParentSession);
        await ExitAsync(_host.Launches["working-fork"], workingSession);
    }

    private static Workstream Card(string key, string title, string? sessionId) =>
        new(key, title, "#208DD7", false, string.Empty, [], "Carry on.", 0, "Doing", false, false, false, sessionId, [], null, DateTimeOffset.UtcNow)
        {
            Area = "Work",
        };

    private async Task PumpAsync()
    {
        foreach (Workstream card in _host.Cards.Where(card => card.LastSessionId is not null))
        {
            _follower.Follow(card.LastSessionId!);
        }

        await _follower.PumpAsync(CancellationToken.None);
    }

    /// <summary>The registry says idle before a session's first turn has run, so the end of a turn is read from its Stop hook.</summary>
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

    private JsonObject ToolResult(string sessionId, int nth)
    {
        JsonObject line = Session.Received(sessionId).Where(received => (string?)received["kind"] == "tool-server-result").ElementAt(nth - 1);
        JsonNode result = line["result"]!;

        Assert.That((bool?)result["isError"], Is.False, result.ToJsonString());

        return (JsonObject)JsonNode.Parse((string)result["content"]![0]!["text"]!)!;
    }

    private static string Describe(SplitOutcome outcome) =>
        outcome.Refusal ?? string.Join(" | ", outcome.Children.Select(child => child.Describe()));

    private static int FreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }

    /// <summary>
    /// The board's side of a split over stand-ins: cards are kept in memory, and a fork is composed
    /// the way the launch coordinator composes one (an empty fork opening plus what the contributors
    /// add) and run through the launcher's own runner.
    /// </summary>
    private sealed class StandInSplitHost(LineageStandInTests test) : ISplitHost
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

        public List<string> Starts { get; } = [];

        /// <summary>A card whose fork is to be made from this session instead of its parent's.</summary>
        public Dictionary<string, string> ForkInstead { get; } = [];

        public bool StartedBeforeTheNext { get; private set; } = true;

        public Workstream Card(string key) => Cards.Single(card => card.Key == key);

        public Workstream Add(Workstream card)
        {
            Workstream placed = card with { WorkingDirectory = test.Session.WorkingDirectory };

            lock (_gate)
            {
                _cards.RemoveAll(known => known.Key == placed.Key);
                _cards.Add(placed);
            }

            test._book.SetCards(Cards);

            return placed;
        }

        public Task<Workstream> CreateCardAsync(ForkCardRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(Add(request.Parent with
            {
                Key = WorkstreamKey.Unique(request.Title, [.. Cards.Select(card => card.Key)]),
                Title = request.Title,
                Prompt = request.Role,
                LastSessionId = null,
            }));

        public Task<ForkStart> StartForkAsync(Workstream child, string parentSessionId, CancellationToken cancellationToken)
        {
            if (Launches.Values.LastOrDefault() is { } previous)
            {
                StartedBeforeTheNext &= previous.Reporter.Started.Task.IsCompleted;
            }

            string sessionId = new SessionIdFactory().Create();
            StandInLaunch launch = Launch(child, sessionId, SessionOpening.ForFork(child, "unused"), ForkScenario,
                ForkInstead.TryGetValue(child.Key, out string? other) ? other : parentSessionId);

            Starts.Add(child.Key);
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
                [new StandInVariables(test.Session.ClaudeHome, scenarioPath), new LineageLaunchContributor(test._book)]) with
            {
                McpConfig = TheseusMcp.ConfigJson(test._server.Port, sessionId),
                AllowedTools = TheseusMcp.AllowedToolsFor(test._handler.ToolNames),
            };

            StandInLaunch launch = test._board.Start(spec);
            Launches[card.Key] = launch;

            return launch;
        }
    }

    /// <summary>What the stand-in needs to find its home and this launch's own scenario.</summary>
    private sealed class StandInVariables(string claudeHome, string scenarioPath) : ILaunchContributor
    {
        public void Contribute(LaunchDraft draft)
        {
            draft.Environment["THESEUS_CLAUDE_HOME"] = claudeHome;
            draft.Environment["THESEUS_STANDIN_SCENARIO"] = scenarioPath;
        }
    }
}
