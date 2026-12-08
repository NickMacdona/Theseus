using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Theseus.Core.Pack;

namespace Theseus.Tests.Pack;

[TestFixture]
[CancelAfter(60_000)]
public class PackProcessRunnerTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly PackProcessRunner _runner = new();
    private readonly ConcurrentQueue<string> _log = new();
    private PackManifest _pack = null!;

    [SetUp]
    public void SetUp()
    {
        _pack = ((PackBinding.Loaded)PackLoader.Load(TestPacks.Folder("synthetic"))).Manifest;
        _log.Clear();
    }

    [Test]
    public async Task StartAsync_EchoesEveryLineWrittenAfterTheStatusLine(CancellationToken cancellationToken)
    {
        await using IPackProcess process = await StartAsync("echo", cancellationToken);
        await using IAsyncEnumerator<string> lines = process.ReadLinesAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);

        Assert.That(await NextAsync(lines), Is.EqualTo("""{"v":1,"type":"source.status","state":"ok"}"""));

        string[] sent = ["""{"n":1}""", """{"n":2,"text":"café"}""", """{"n":3}"""];
        foreach (string line in sent)
        {
            await process.WriteLineAsync(line, cancellationToken);
        }

        List<string> echoed = [];
        for (int index = 0; index < sent.Length; index++)
        {
            using JsonDocument echo = JsonDocument.Parse(await NextAsync(lines));
            Assert.That(echo.RootElement.GetProperty("type").GetString(), Is.EqualTo("echo"));
            echoed.Add(echo.RootElement.GetProperty("line").GetString()!);
        }

        Assert.That(echoed, Is.EqualTo(sent));
    }

    [Test]
    public async Task StartAsync_CarriesNonAsciiTextBothWaysAsUtf8(CancellationToken cancellationToken)
    {
        await using IPackProcess process = await StartAsync("echo", cancellationToken);
        await using IAsyncEnumerator<string> lines = process.ReadLinesAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        await NextAsync(lines);

        await process.WriteLineAsync("café über", cancellationToken);

        using JsonDocument echo = JsonDocument.Parse(await NextAsync(lines));
        Assert.That(echo.RootElement.GetProperty("line").GetString(), Is.EqualTo("café über"));
    }

    [Test]
    public async Task StartAsync_ForwardsStandardErrorLinesToTheLog(CancellationToken cancellationToken)
    {
        await using IPackProcess process = await StartAsync("echo", cancellationToken);
        await using IAsyncEnumerator<string> lines = process.ReadLinesAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        await NextAsync(lines);

        await process.StopAsync(Patience, cancellationToken);

        Assert.That(_log, Does.Contain("echo source started"));
    }

    [Test]
    public async Task StartAsync_PassesEnvironmentAdditionsToTheProcess(CancellationToken cancellationToken)
    {
        PackEventSource source = new("env", _pack.Root, "powershell",
            ["-NoProfile", "-NonInteractive", "-Command", "[Console]::Out.WriteLine($env:THESEUS_PACK_TEST)"]);
        Dictionary<string, string> environment = new() { ["THESEUS_PACK_TEST"] = "from-the-engine" };

        await using IPackProcess process = await _runner.StartAsync(source, environment, _log.Enqueue, cancellationToken);
        await using IAsyncEnumerator<string> lines = process.ReadLinesAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);

        Assert.That(await NextAsync(lines), Is.EqualTo("from-the-engine"));
    }

    [Test]
    public async Task StartAsync_RunsInThePackRoot(CancellationToken cancellationToken)
    {
        PackEventSource source = new("cwd", _pack.Root, "powershell",
            ["-NoProfile", "-NonInteractive", "-Command", "[Console]::Out.WriteLine((Get-Location).Path)"]);

        await using IPackProcess process = await _runner.StartAsync(source, null, _log.Enqueue, cancellationToken);
        await using IAsyncEnumerator<string> lines = process.ReadLinesAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);

        Assert.That(await NextAsync(lines), Is.EqualTo(_pack.Root).IgnoreCase);
    }

    [Test]
    public void StartAsync_ThrowsNamingTheCommandWhenItCannotBeStarted()
    {
        PackEventSource source = new("ghost", _pack.Root, "theseus-no-such-command-anywhere", []);

        PackProcessStartException exception = Assert.ThrowsAsync<PackProcessStartException>(
            () => _runner.StartAsync(source, null, _log.Enqueue, CancellationToken.None))!;

        Assert.That(exception.Command, Is.EqualTo("theseus-no-such-command-anywhere"));
        Assert.That(exception.Reason, Is.Not.Empty);
    }

    [Test]
    public async Task StopAsync_ClosesStandardInputAndTheSourceExitsByItself(CancellationToken cancellationToken)
    {
        await using IPackProcess process = await StartAsync("echo", cancellationToken);
        await using IAsyncEnumerator<string> lines = process.ReadLinesAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        await NextAsync(lines);

        PackStopResult result = await process.StopAsync(Patience, cancellationToken);

        Assert.That(result, Is.EqualTo(PackStopResult.Exited));
        Assert.That(await process.Exited, Is.Zero);
    }

    [Test]
    public async Task StopAsync_KillsTheWholeTreeWhenTheSourceIgnoresStandardInputClosing(CancellationToken cancellationToken)
    {
        await using IPackProcess process = await StartAsync("stubborn", cancellationToken);
        await using IAsyncEnumerator<string> lines = process.ReadLinesAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        using JsonDocument child = JsonDocument.Parse(await NextAsync(lines));
        int childId = child.RootElement.GetProperty("pid").GetInt32();

        Stopwatch stopwatch = Stopwatch.StartNew();
        PackStopResult result = await process.StopAsync(TimeSpan.FromMilliseconds(500), cancellationToken);

        Assert.That(result, Is.EqualTo(PackStopResult.Killed));
        Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));
        Assert.That(HasExitedWithin(childId, TimeSpan.FromSeconds(10)), Is.True, "the source's child process survived");
    }

    [Test]
    public async Task Exited_GivesTheExitCodeWhenTheSourceExitsOnItsOwn(CancellationToken cancellationToken)
    {
        await using IPackProcess process = await StartAsync("echo", cancellationToken);

        await process.WriteLineAsync("""{"type":"exit","code":7}""", cancellationToken);

        Assert.That(await process.Exited.WaitAsync(Patience, cancellationToken), Is.EqualTo(7));
    }

    [Test]
    public async Task ReadLinesAsync_EndsWhenTheSourceExits(CancellationToken cancellationToken)
    {
        await using IPackProcess process = await StartAsync("echo", cancellationToken);
        await process.WriteLineAsync("""{"type":"exit","code":0}""", cancellationToken);

        List<string> lines = [];
        await foreach (string line in process.ReadLinesAsync(cancellationToken))
        {
            lines.Add(line);
        }

        Assert.That(lines, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ReadLinesAsync_DiscardsAnIncompleteFinalLineAndLogsIt(CancellationToken cancellationToken)
    {
        PackEventSource source = new("partial", _pack.Root, "powershell",
            ["-NoProfile", "-NonInteractive", "-Command", "[Console]::Out.Write(\"whole`npart\")"]);

        await using IPackProcess process = await _runner.StartAsync(source, null, _log.Enqueue, cancellationToken);
        List<string> lines = [];
        await foreach (string line in process.ReadLinesAsync(cancellationToken))
        {
            lines.Add(line);
        }

        Assert.That(lines, Is.EqualTo(new[] { "whole" }));
        Assert.That(_log, Has.Some.Contains("part"));
    }

    [Test]
    public async Task WriteLineAsync_RejectsTextWithALineBreak(CancellationToken cancellationToken)
    {
        await using IPackProcess process = await StartAsync("echo", cancellationToken);

        Assert.ThrowsAsync<ArgumentException>(() => process.WriteLineAsync("{\n}", cancellationToken));
    }

    [Test]
    public async Task WriteLineAsync_RefusesAfterStop(CancellationToken cancellationToken)
    {
        await using IPackProcess process = await StartAsync("echo", cancellationToken);
        await process.StopAsync(Patience, cancellationToken);

        Assert.ThrowsAsync<InvalidOperationException>(() => process.WriteLineAsync("{}", cancellationToken));
    }

    private Task<IPackProcess> StartAsync(string name, CancellationToken cancellationToken) =>
        _runner.StartAsync(_pack.EventSources.Single(source => source.Name == name), null, _log.Enqueue, cancellationToken);

    private static async Task<string> NextAsync(IAsyncEnumerator<string> lines)
    {
        bool moved = await lines.MoveNextAsync().AsTask().WaitAsync(Patience);
        Assert.That(moved, Is.True, "stdout closed before the expected line");
        return lines.Current;
    }

    private static bool HasExitedWithin(int processId, TimeSpan limit)
    {
        Process child;
        try
        {
            child = Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            return true;
        }

        using (child)
        {
            return child.WaitForExit(limit);
        }
    }
}
