using System.Diagnostics;
using Theseus.Core.Pack;

namespace Theseus.Tests.Pack;

[TestFixture]
[CancelAfter(60_000)]
public class PackActionRunnerTests
{
    private readonly PackActionRunner _runner = new();
    private PackManifest _pack = null!;

    [SetUp]
    public void SetUp() =>
        _pack = ((PackBinding.Loaded)PackLoader.Load(TestPacks.Folder("synthetic"))).Manifest;

    [Test]
    public async Task RunAsync_ReturnsOkWithTheActionsMessage(CancellationToken cancellationToken)
    {
        PackActionResult result = await _runner.RunAsync(Action("echo"), """{"item":1}""", cancellationToken);

        Assert.That(result, Is.EqualTo(new PackActionResult.Ok("echo", null)));
    }

    [Test]
    public async Task RunAsync_ReturnsNotOkWithTheMessageAndUrlTheActionGave(CancellationToken cancellationToken)
    {
        PackActionResult result = await _runner.RunAsync(Action("decline"), """{"reason":"already mirrored"}""", cancellationToken);

        Assert.That(result, Is.EqualTo(new PackActionResult.NotOk("already mirrored", "https://example.invalid/item/1")));
    }

    [Test]
    public async Task RunAsync_ReportsOutputThatIsNotJsonWithTheOutput(CancellationToken cancellationToken)
    {
        PackActionResult result = await _runner.RunAsync(Action("not-json"), "{}", cancellationToken);

        Assert.That(result, Is.TypeOf<PackActionResult.UnexpectedOutput>());
        Assert.That(((PackActionResult.UnexpectedOutput)result).StandardOutput, Does.Contain("this is not json"));
    }

    [TestCase("""{"ok":"yes","message":"m"}""")]
    [TestCase("""{"ok":true}""")]
    [TestCase("""{"ok":true,"message":"m","url":5}""")]
    [TestCase("""{"ok":true,"message":"m","extra":1}""")]
    [TestCase("""[true]""")]
    [TestCase("""{"ok":true,"message":"m"} {"ok":true,"message":"m"}""")]
    public async Task RunAsync_ReportsJsonThatIsNotTheExpectedShape(string output, CancellationToken cancellationToken)
    {
        PackActionResult result = await _runner.RunAsync(Printing(output), "{}", cancellationToken);

        Assert.That(result, Is.TypeOf<PackActionResult.UnexpectedOutput>());
    }

    [Test]
    public async Task RunAsync_AcceptsAResultWithNoUrl(CancellationToken cancellationToken)
    {
        PackActionResult result = await _runner.RunAsync(Printing("""{"ok":true,"message":"done"}"""), "{}", cancellationToken);

        Assert.That(result, Is.EqualTo(new PackActionResult.Ok("done", null)));
    }

    [Test]
    public async Task RunAsync_ReportsANonZeroExitWithItsCodeAndStandardError(CancellationToken cancellationToken)
    {
        PackActionResult result = await _runner.RunAsync(Action("exit-three"), "{}", cancellationToken);

        Assert.That(result, Is.TypeOf<PackActionResult.NonZeroExit>());
        PackActionResult.NonZeroExit exit = (PackActionResult.NonZeroExit)result;
        Assert.That(exit.ExitCode, Is.EqualTo(3));
        Assert.That(exit.StandardError, Does.Contain("failing on purpose"));
    }

    [Test]
    public async Task RunAsync_ReportsATimeoutAndKillsTheAction(CancellationToken cancellationToken)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();

        PackActionResult result = await _runner.RunAsync(Action("slow"), "{}", cancellationToken);

        Assert.That(result, Is.TypeOf<PackActionResult.TimedOut>());
        Assert.That(((PackActionResult.TimedOut)result).Timeout, Is.EqualTo(TimeSpan.FromSeconds(1)));
        Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));
    }

    [Test]
    public async Task RunAsync_ReportsACommandThatCannotBeStartedWithTheReason(CancellationToken cancellationToken)
    {
        PackAction action = new("ghost", _pack.Root, "theseus-no-such-command-anywhere", [], TimeSpan.FromSeconds(5));

        PackActionResult result = await _runner.RunAsync(action, "{}", cancellationToken);

        Assert.That(result, Is.TypeOf<PackActionResult.CouldNotStart>());
        Assert.That(((PackActionResult.CouldNotStart)result).Reason, Does.Contain("theseus-no-such-command-anywhere"));
    }

    [Test]
    public void RunAsync_ThrowsWhenTheCallerCancelsRatherThanReportingATimeout()
    {
        using CancellationTokenSource cancellation = new(TimeSpan.FromMilliseconds(300));
        PackAction slow = Action("slow") with { Timeout = TimeSpan.FromSeconds(30) };

        Assert.That(async () => await _runner.RunAsync(slow, "{}", cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task RunAsync_PassesEnvironmentAdditionsToTheAction(CancellationToken cancellationToken)
    {
        PackActionRunner runner = new(new Dictionary<string, string> { ["THESEUS_PACK_TEST"] = "from-the-engine" });
        PackAction action = new("env", _pack.Root, "powershell",
            ["-NoProfile", "-NonInteractive", "-Command",
                "[Console]::Out.Write('{\"ok\":true,\"message\":\"' + $env:THESEUS_PACK_TEST + '\"}')"],
            TimeSpan.FromSeconds(30));

        PackActionResult result = await runner.RunAsync(action, "{}", cancellationToken);

        Assert.That(result, Is.EqualTo(new PackActionResult.Ok("from-the-engine", null)));
    }

    private PackAction Action(string name) => _pack.Actions.Single(action => action.Name == name);

    private PackAction Printing(string output) =>
        new("print", _pack.Root, "powershell",
            ["-NoProfile", "-NonInteractive", "-Command", $"[Console]::Out.Write('{output.Replace("'", "''", StringComparison.Ordinal)}')"],
            TimeSpan.FromSeconds(30));
}
