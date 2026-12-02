using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Attention;
using Theseus.Model.Colour;
using Theseus.Model.Domain;
using Theseus.Model.Guards;
using Theseus.Model.Locks;
using Theseus.Model.Mcp;
using Theseus.Model.Persistence;
using Theseus.Model.Projects;
using Theseus.Model.Running;
using Theseus.Model.Settings;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Performance;

/// <summary>
/// The measured baseline for the plan's speed rows and hot spots (Nigel, 2026-12-01), written as
/// a Markdown table. It runs on the synthetic fixture, or, when <c>THESEUS_PERF_DATA</c> names one, on a copy of a real
/// data folder laid out with its plans in <c>plans</c> and its projects in <c>projects</c>. Never point it at the live
/// folder: the lock and MCP measures write to what they are given. The table goes to <c>THESEUS_PERF_REPORT</c> if set.
/// </summary>
[TestFixture]
[Explicit("Measures the baseline; minutes long, and only meaningful on a quiet machine")]
[NonParallelizable]
public class PerformanceBaselineTests
{
    private const int Pollers = 20;

    private readonly StringBuilder _table = new();

    [Test]
    public async Task TheBaseline_ForEverySpeedRowAndHotSpot_IsMeasuredAndWritten()
    {
        string? copy = Environment.GetEnvironmentVariable("THESEUS_PERF_DATA");
        using SyntheticDataFolder? synthetic = string.IsNullOrWhiteSpace(copy) ? SyntheticDataFolder.Create() : null;
        DataFolderPaths paths = synthetic?.Paths
            ?? DataFolderPaths.In(copy!, Path.Combine(copy!, "plans"), Path.Combine(copy!, "projects"));

        if (synthetic is null)
        {
            // The copy's settings still name the live plans and projects; they are pointed at the copied ones first.
            SettingsStore settings = new(paths.Settings);
            settings.Write(settings.Read() with { PlanDirectory = paths.Plans, ProjectsFolder = paths.Projects });
        }

        PerformanceMeasures measures = new(paths);

        _table.AppendLine($"Data: {(synthetic is null ? "a copy of a real data folder" : "the synthetic fixture")}, "
            + $"{measures.Cards.Count} cards, {File.ReadLines(paths.Runs).Count()} runs.jsonl lines, "
            + $"{(File.Exists(paths.Ledger) ? File.ReadLines(paths.Ledger).Count() : 0)} ledger lines")
            .AppendLine()
            .AppendLine("| Measure | Fastest ms | p50 ms | p95 ms | p99 ms | KB per run |")
            .AppendLine("|---|---|---|---|---|---|");

        foreach (Measure measure in measures.All())
        {
            Row(measure.Name, Timing.Of(measure, measure.Name == "mcp tool" || measure.Name == "runs read" ? 20 : 40));
        }

        Row("refresh's file reads, summed (board, lifecycles' runs read x2, projects, handoffs, settings x86)", Sum(measures));
        Row("mcp tool whoami, p95 over 40 calls", Timing.Of(new Measure("mcp", () =>
            measures.Mcp.Handle("session-1", PerformanceMeasures.ToolCall("whoami"), null)), 40));
        Row($"lock HTTP check, {Pollers} pollers, nothing else happening", await PollLocks(paths, cleanUp: TimeSpan.Zero));
        Row($"lock HTTP check, {Pollers} pollers, during a 3 s clean-up", await PollLocks(paths, cleanUp: TimeSpan.FromSeconds(3)));
        Row("hook process, PreToolUse on another tool", Hook("""{"session_id":"perf-measure","hook_event_name":"PreToolUse","tool_name":"Read"}"""));
        Row("hook process, no session (its floor)", Hook("{}"));
        HotSpots(paths);

        string report = _table.ToString();

        TestContext.Out.WriteLine(report);

        if (Environment.GetEnvironmentVariable("THESEUS_PERF_REPORT") is { Length: > 0 } output)
        {
            File.WriteAllText(output, report);
        }
    }

    private void HotSpots(DataFolderPaths paths)
    {
        string scratch = Path.Combine(Path.GetTempPath(), $"theseus-hotspots-{Guid.NewGuid():N}");
        Directory.CreateDirectory(scratch);

        try
        {
            PlanStore plans = new(scratch);
            File.WriteAllText(plans.PathFor("broken"), "{ not json");
            Row("hot spot: PlanStore retries on one unreadable plan", Timing.Of(new Measure("plan", () => plans.TryRead("broken")), 5));

            string repository = new SourceTree().Root;
            Row("hot spot: git rev-parse at run start, one folder", Timing.Of(new Measure("git", () => RunProgress.Heads([repository])), 10));

            NewWorkstreamViewModel composer = new(new PlanStore(paths.Plans), new TabColourAllocator(), () => ["New"], () => ["Dev"],
                _ => { }) { Title = "A new workstream" };
            Row("hot spot: NewWorkstreamViewModel.Key, one get", Timing.Of(new Measure("key", () => _ = composer.Key), 40));

            SettingsViewModel options = new(new SettingsStore(paths.Settings), () => { });
            Row("hot spot: SettingsViewModel.TerminalState, one get", Timing.Of(new Measure("terminal", () => _ = options.TerminalState), 20));

            Row("hot spot: guard setup check at start-up (reads the user's Claude settings)",
                Timing.Of(new Measure("guards", () => GuardSetupCheck.ForUser().Findings()), 10));

            List<PieceOfWork> pieces = [.. ProjectCatalog.Read(paths.Projects).Where(reading => reading.IsReadable)
                .SelectMany(reading => PiecesOfWork.Build(reading, _ => null, [], []))];
            Row($"hot spot: PieceOfWork.Status for all {pieces.Count} pieces", Timing.Of(new Measure("status", () =>
            {
                foreach (PieceOfWork piece in pieces)
                {
                    _ = piece.Status;
                }
            }), 40));
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    private static Timing Sum(PerformanceMeasures measures)
    {
        Dictionary<string, Measure> byName = measures.All().ToDictionary(measure => measure.Name);
        string[] parts = ["board refresh", "runs read", "runs read", "project views", "handoff search",
            $"settings read x{PerformanceMeasures.SettingsReadsPerPass}"];

        return Timing.Of(new Measure("sum", () =>
        {
            foreach (string part in parts)
            {
                byName[part].Run();
            }
        }), 10);
    }

    private static async Task<Timing> PollLocks(DataFolderPaths paths, TimeSpan cleanUp)
    {
        string folder = Path.Combine(Path.GetTempPath(), $"theseus-perf-locks-{Guid.NewGuid():N}");
        SwitchableLiveness liveness = new();
        SlowCleaner cleaner = new(cleanUp);
        LockBook book = new(new LockStateStore(Path.Combine(folder, "locks.json")), new LockHistory(Path.Combine(folder, "history.jsonl")),
            liveness, new SystemClock(), cleaner: cleaner);
        McpHandler handler = new(new WorkLog(Path.Combine(folder, "work.jsonl")), () => [],
            sessionId => new McpSession(sessionId, "card-000", "Workstream 0"), () => DateTimeOffset.UtcNow);

        try
        {
            return await Poll(handler, book, liveness, cleaner, cleanUp);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static async Task<Timing> Poll(McpHandler handler, LockBook book, SwitchableLiveness liveness, SlowCleaner cleaner,
        TimeSpan cleanUp)
    {
        int port = FreePort();

        const string lockSecret = "baseline-lock-secret";
        await using McpHttpServer server = new(handler, port,
            new LocalRequestGate(new SessionSecrets(new byte[32]), _ => false, lockSecret), new LockHttpApi(book, () => DateTimeOffset.UtcNow));
        Assert.That(server.Start(), Is.True);

        using HttpClient client = new();
        client.DefaultRequestHeaders.Add("Authorization", $"Bearer {lockSecret}");
        string url = $"http://localhost:{port}/locks/";
        JsonNode holder = await Post(client, url + "request",
            """{"lock":"tests","who":"holder","purpose":"suite","mode":"process","scope":"sql-containers"}""");
        string holderToken = holder["token"]!.GetValue<string>();
        await Post(client, url + "attach", $$"""{"token":"{{holderToken}}","pid":4242}""");

        List<string> tokens = [];

        for (int poller = 0; poller < Pollers; poller++)
        {
            JsonNode queued = await Post(client, url + "request",
                $$"""{"lock":"tests","who":"poller-{{poller}}","purpose":"suite","mode":"process"}""");
            tokens.Add(queued["token"]!.GetValue<string>());
        }

        if (cleanUp > TimeSpan.Zero)
        {
            liveness.Dead = true;
        }

        List<double> latencies = [];
        DateTime until = DateTime.UtcNow.AddSeconds(5);

        await Task.WhenAll(tokens.Select(token => Task.Run(async () =>
        {
            while (DateTime.UtcNow < until)
            {
                long start = Stopwatch.GetTimestamp();
                await Post(client, url + "check", $$"""{"token":"{{token}}"}""");
                double took = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

                lock (latencies)
                {
                    latencies.Add(took);
                }

                await Task.Delay(50);
            }
        })));

        if (cleanUp > TimeSpan.Zero)
        {
            Assert.That(cleaner.Calls, Is.GreaterThan(0), "the clean-up never ran, so this measured nothing");
        }

        return Timing.From(latencies);
    }

    private static async Task<JsonNode> Post(HttpClient client, string url, string body)
    {
        using HttpResponseMessage response = await client.PostAsync(url, new StringContent(body, Encoding.UTF8, "application/json"));

        return JsonNode.Parse(await response.Content.ReadAsStringAsync()) ?? new JsonObject();
    }

    private static Timing Hook(string input)
    {
        string hook = Path.Combine(new SourceTree().Hook, "bin", "Debug", "net11.0", "Theseus.Hook.exe");

        if (!File.Exists(hook))
        {
            Assert.Ignore($"Build Theseus.Hook first: {hook}");
        }

        return Timing.Of(new Measure("hook", () =>
        {
            using Process process = Process.Start(new ProcessStartInfo(hook)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            })!;

            process.StandardInput.Write(input);
            process.StandardInput.Close();
            process.StandardOutput.ReadToEnd();
            process.WaitForExit();
        }), 30);
    }

    private void Row(string name, Timing timing) =>
        _table.AppendLine($"| {name} | {timing.Fastest:0.0} | {timing.Percentile(0.5):0.0} | {timing.Percentile(0.95):0.0} | "
            + $"{timing.Percentile(0.99):0.0} | {(timing.AllocatedBytes > 0 ? (timing.AllocatedBytes / 1024).ToString() : "")} |");

    private static int FreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }

    private sealed class SwitchableLiveness : ILockLiveness
    {
        public bool Dead { get; set; }

        public string? StartOf(int processId) => Dead ? null : "start";

        public bool IsSessionAlive(string sessionId) => true;
    }

    private sealed class SlowCleaner(TimeSpan takes) : IOrphanCleaner
    {
        public int Calls { get; private set; }

        public string? Clean(IReadOnlyList<HeldProcess> testHosts, DateTimeOffset fromUtc, DateTimeOffset toUtc)
        {
            Calls++;
            Thread.Sleep(takes);

            return "Cleaned up.";
        }
    }
}
