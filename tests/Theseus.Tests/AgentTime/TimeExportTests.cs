using System.Text.Json;
using System.Text.Json.Nodes;
using Theseus.Core.AgentTime;
using Theseus.Core.Domain;
using Theseus.Core.Pack;
using Theseus.Core.Persistence;

namespace Theseus.Tests.AgentTime;

/// <summary>The export document, what is remembered as handed out, and posting through a pack action.</summary>
[TestFixture]
public class TimeExportTests
{
    private const string Builder = "a1a1a1a1a1a1a1a1a";
    private const string Reader = "c3c3c3c3c3c3c3c3c";

    private static readonly DateOnly Day = DateOnly.FromDateTime(TimeLines.Start.UtcDateTime);

    private TimeBed _bed = null!;
    private Workstream _card = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new TimeBed();
        _card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA, "KEY-1");
    }

    [TearDown]
    public async Task TearDown() => await _bed.DisposeAsync();

    [Test]
    public async Task Export_WritesOneEntryPerTicketPerDayWithTheBreakdown()
    {
        await WorkAsync();

        TimeExportResult result = await _bed.Exporter.ExportAsync(Day, Day, CancellationToken.None);
        JsonObject written = JsonNode.Parse(await File.ReadAllTextAsync(result.Path!))!.AsObject();
        ExportEntry entry = result.Document.Entries.Single();

        Assert.Multiple(() =>
        {
            Assert.That(Path.GetDirectoryName(result.Path), Is.EqualTo(_bed.TimePaths.ExportsDirectory));
            Assert.That((entry.Ticket, entry.Day, entry.AgentSeconds, entry.TotalAgentSeconds, entry.PreviouslyExportedSeconds, entry.IsDelta),
                Is.EqualTo(("KEY-1", Day, 50L * 60, 50L * 60, 0L, false)));
            Assert.That(entry.AttendedSeconds, Is.EqualTo(5 * 60));
            Assert.That(entry.Sessions, Is.EqualTo(new[] { new ExportSession(TimeBed.Card, TimeBed.SessionA, 30 * 60, 0, 0) }));
            Assert.That(entry.SubAgentsCounted.Select(agent => (agent.AgentId, agent.Seconds, agent.Reason)),
                Is.EqualTo(new[] { (Builder, 20L * 60, "wrote a file: Write <root>/a.cs") }));
            Assert.That(entry.SubAgentsNotCounted.Select(agent => (agent.AgentId, agent.Seconds, agent.Reason)),
                Is.EqualTo(new[] { (Reader, 10L * 60, AgentTimeRules.NotCountedReason) }));
            Assert.That(result.Document.Corrections, Is.Empty);
            Assert.That((string?)written["entries"]![0]!["day"], Is.EqualTo(Day.ToString("yyyy-MM-dd")));
            Assert.That((long?)written["entries"]![0]!["agentSeconds"], Is.EqualTo(50 * 60));
            Assert.That(JsonSerializer.Deserialize<TimeExportDocument>(written, TheseusJson.Readable)!.Id, Is.EqualTo(result.Document.Id));
        });
    }

    [Test]
    public async Task Export_OfAnOverlappingRangeCarriesOnlyWhatWasAddedSince()
    {
        await WorkAsync();
        await _bed.Exporter.ExportAsync(Day, Day, CancellationToken.None);

        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(100), TimeLines.Assistant(101), TimeLines.TurnDuration(115, 15));
        await _bed.FiguresAsync(_card);
        _bed.Clock.UtcNow = _bed.Clock.UtcNow.AddMinutes(1);

        TimeExportResult second = await _bed.Exporter.ExportAsync(Day.AddDays(-3), Day, CancellationToken.None);
        TimeExportResult third = await _bed.Exporter.ExportAsync(Day.AddDays(-3), Day, CancellationToken.None);
        ExportEntry entry = second.Document.Entries.Single();
        ExportLedgerData ledger = await _bed.Ledger.ReadAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That((entry.AgentSeconds, entry.TotalAgentSeconds, entry.PreviouslyExportedSeconds, entry.IsDelta),
                Is.EqualTo((15L * 60, 65L * 60, 50L * 60, true)));
            Assert.That((third.Path, third.Document.Entries.Count), Is.EqualTo(((string?)null, 0)), "nothing is handed out twice");
            Assert.That(ledger.HandedOut[TimeExportLedger.Key("KEY-1", Day)], Is.EqualTo(65 * 60));
            Assert.That(ledger.Exports.Select(export => export.AgentSeconds), Is.EqualTo(new[] { 50L * 60, 15L * 60 }));
        });
    }

    [Test]
    public async Task Export_CarriesTheExcludedSilencesPerEntryAndNeverPostsThem()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(10), TimeLines.ToolResult(100), TimeLines.Assistant(105),
            TimeLines.ToolResult(200), TimeLines.Assistant(210));
        await _bed.FiguresAsync(_card);

        TimeExportResult result = await _bed.Exporter.ExportAsync(Day, Day, CancellationToken.None);
        JsonObject written = JsonNode.Parse(await File.ReadAllTextAsync(result.Path!))!.AsObject();
        ExportEntry entry = result.Document.Entries.Single();

        Assert.Multiple(() =>
        {
            Assert.That((entry.AgentSeconds, entry.TotalAgentSeconds, entry.ExcludedSilenceSeconds, entry.ExcludedSilences),
                Is.EqualTo((25L * 60, 25L * 60, 185L * 60, 2)));
            Assert.That(entry.Sessions, Is.EqualTo(new[] { new ExportSession(TimeBed.Card, TimeBed.SessionA, 25 * 60, 185 * 60, 2) }));
            Assert.That((int?)written["schemaVersion"], Is.EqualTo(TimeExportDocument.CurrentSchemaVersion));
            Assert.That((long?)written["entries"]![0]!["excludedSilenceSeconds"], Is.EqualTo(185 * 60));
            Assert.That((int?)written["entries"]![0]!["excludedSilences"], Is.EqualTo(2));
            Assert.That((long?)written["entries"]![0]!["agentSeconds"], Is.EqualTo(25 * 60));
        });
    }

    [Test]
    public async Task Export_ReportsAFigureThatWentDownInsteadOfExportingANegative()
    {
        await WorkAsync();
        await _bed.Exporter.ExportAsync(Day, Day, CancellationToken.None);

        // A sleep interval recorded later takes time out of what was already exported.
        _bed.WriteSleep(TimeLines.At(15), TimeLines.At(25));
        _bed.Clock.UtcNow = _bed.Clock.UtcNow.AddMinutes(1);

        TimeExportResult result = await _bed.Exporter.ExportAsync(Day, Day, CancellationToken.None);
        ExportLedgerData ledger = await _bed.Ledger.ReadAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Document.Entries, Is.Empty);
            Assert.That(result.Document.Corrections, Is.EqualTo(new[] { new ExportCorrection("KEY-1", Day, 50 * 60, 30 * 60, -20 * 60) }));
            Assert.That(result.Path, Is.Not.Null.And.Exist, "the owner is shown a document that reports it");
            Assert.That(ledger.HandedOut[TimeExportLedger.Key("KEY-1", Day)], Is.EqualTo(50 * 60), "what was handed out is not rewritten");
        });
    }

    [Test]
    public async Task Export_ListsTimeWithNoTicketForInformationAndNeverRemembersIt()
    {
        _card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA);
        await WorkAsync();

        TimeExportResult first = await _bed.Exporter.ExportAsync(Day, Day, CancellationToken.None);
        _bed.Clock.UtcNow = _bed.Clock.UtcNow.AddMinutes(1);
        TimeExportResult second = await _bed.Exporter.ExportAsync(Day, Day, CancellationToken.None);

        Assert.That(first.Document.Entries, Is.Empty);
        Assert.That(first.Document.NoTicket.Select(entry => (entry.Ticket, entry.AgentSeconds)), Is.EqualTo(new[] { ((string?)null, 50L * 60) }));
        Assert.That(second.Document.NoTicket.Single().AgentSeconds, Is.EqualTo(50 * 60));
    }

    [Test]
    public void Export_RefusesARangeThatEndsBeforeItStarts()
    {
        Assert.That(async () => await _bed.Exporter.ExportAsync(Day, Day.AddDays(-1), CancellationToken.None),
            Throws.ArgumentException);
    }

    [Test]
    public async Task Post_MarksTheExportAsPostedOnlyWhenTheActionSaysOk()
    {
        await WorkAsync();
        TimeExportResult export = await _bed.Exporter.ExportAsync(Day, Day, CancellationToken.None);
        FakeRunner runner = new(new PackActionResult.Ok("Logged 50m.", "https://tracker.example/worklog/1"));
        TimePoster poster = Poster(runner);

        TimePostOutcome outcome = await poster.PostAsync(export.Document.Id, CancellationToken.None);
        TimePostOutcome again = await poster.PostAsync(export.Document.Id, CancellationToken.None);
        ExportRecord record = (await _bed.Ledger.ReadAsync(CancellationToken.None)).Exports.Single();

        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(new TimePostOutcome(TimePostKind.Posted, "Posted: Logged 50m.", "https://tracker.example/worklog/1")));
            Assert.That(record.Posted, Is.EqualTo(new ExportPosted(_bed.Clock.UtcNow, "Posted: Logged 50m.", "https://tracker.example/worklog/1")));
            Assert.That(again.Kind, Is.EqualTo(TimePostKind.AlreadyPosted));
            Assert.That(runner.Calls, Has.Count.EqualTo(1), "an export is posted once");
            Assert.That(runner.Calls[0].Action.Name, Is.EqualTo(TimePoster.ActionName));
            Assert.That(runner.Calls[0].Payload, Is.EqualTo(File.ReadAllText(export.Path!)), "the payload is the export document");
        });
    }

    [TestCaseSource(nameof(Failures))]
    public async Task Post_ShowsEachWayOfFailingDistinctlyAndLeavesTheExportUnposted(
        PackActionResult result, TimePostKind kind, string text)
    {
        await WorkAsync();
        TimeExportResult export = await _bed.Exporter.ExportAsync(Day, Day, CancellationToken.None);

        TimePostOutcome outcome = await Poster(new FakeRunner(result)).PostAsync(export.Document.Id, CancellationToken.None);
        ExportRecord record = (await _bed.Ledger.ReadAsync(CancellationToken.None)).Exports.Single();

        Assert.That((outcome.Kind, outcome.Text), Is.EqualTo((kind, text)));
        Assert.That((record.Posted, record.LastPostOutcome), Is.EqualTo(((ExportPosted?)null, text)));
    }

    [Test]
    public void Poster_IsUnavailableWithoutAPackOrWithoutTheAction()
    {
        TimePoster none = new(PackBinding.None.Instance, new FakeRunner(null!), _bed.Ledger, _bed.Clock);
        TimePoster other = new(Pack("echo"), new FakeRunner(null!), _bed.Ledger, _bed.Clock);
        TimePoster invalid = new(new PackBinding.Invalid("<packs>/broken", []), new FakeRunner(null!), _bed.Ledger, _bed.Clock);

        Assert.Multiple(() =>
        {
            Assert.That((none.IsAvailable, none.Availability), Is.EqualTo((false,
                "Posting is not configured: no pack is loaded. A pack offers it by declaring an action named time.post.")));
            Assert.That((other.IsAvailable, other.Availability), Is.EqualTo((false,
                "Posting is not configured: the pack synthetic declares no action named time.post.")));
            Assert.That((invalid.IsAvailable, invalid.Availability), Is.EqualTo((false,
                "Posting is unavailable: the pack at <packs>/broken is invalid.")));
            Assert.That(async () => await none.PostAsync("any", CancellationToken.None), Throws.InvalidOperationException);
        });
    }

    private static IEnumerable<TestCaseData> Failures()
    {
        yield return new TestCaseData(new PackActionResult.NotOk("The ticket is closed.", null), TimePostKind.Refused,
            "Not posted, the action said: The ticket is closed.").SetArgDisplayNames("not ok");
        yield return new TestCaseData(new PackActionResult.UnexpectedOutput("stdout is JSON but not an object.", "[]", string.Empty),
            TimePostKind.UnexpectedOutput,
            "Not marked as posted: the action's output was not understood. stdout is JSON but not an object.").SetArgDisplayNames("bad output");
        yield return new TestCaseData(new PackActionResult.NonZeroExit(3, string.Empty, "first\nno credentials\n"), TimePostKind.NonZeroExit,
            "Not posted: the action exited with code 3. no credentials").SetArgDisplayNames("non-zero exit");
        yield return new TestCaseData(new PackActionResult.TimedOut(TimeSpan.FromSeconds(60), string.Empty, string.Empty), TimePostKind.TimedOut,
            "Not marked as posted: the action was stopped after 60 seconds without finishing.").SetArgDisplayNames("timed out");
        yield return new TestCaseData(new PackActionResult.CouldNotStart("Could not start 'post-time': not found"), TimePostKind.CouldNotStart,
            "Not posted: the action could not be started. Could not start 'post-time': not found").SetArgDisplayNames("could not start");
    }

    /// <summary>Thirty minutes of session, a builder for twenty of them, a reader for ten, five minutes attended.</summary>
    private async Task WorkAsync()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(30, 30));
        _bed.WriteSubAgent(TimeBed.SessionA, Builder, null, true,
            TimeLines.Prompt(5), TimeLines.Assistant(6, ("Write", "<root>/a.cs", null)), TimeLines.ToolResult(25));
        _bed.WriteSubAgent(TimeBed.SessionA, Reader, null, true,
            TimeLines.Prompt(5), TimeLines.Assistant(6, ("Read", "<root>/a.cs", null)), TimeLines.ToolResult(15));
        _bed.WriteAttention(new Theseus.Core.Attention.AttentionInterval(
            Theseus.Core.Attention.AttentionKind.Attended, TimeBed.Card, TimeLines.At(0), TimeLines.At(5)));

        await _bed.FiguresAsync(_card);
    }

    private TimePoster Poster(IPackActionRunner runner) => new(Pack(TimePoster.ActionName), runner, _bed.Ledger, _bed.Clock);

    private static PackBinding Pack(string action) => new PackBinding.Loaded(new PackManifest("<packs>/synthetic", "synthetic", null, [],
        [new PackAction(action, "<packs>/synthetic", "post-time", [], PackAction.DefaultTimeout)], [], [], []));

    private sealed class FakeRunner(PackActionResult result) : IPackActionRunner
    {
        public List<(PackAction Action, string Payload)> Calls { get; } = [];

        public Task<PackActionResult> RunAsync(PackAction action, string jsonPayload, CancellationToken cancellationToken)
        {
            Calls.Add((action, jsonPayload));

            return Task.FromResult(result);
        }
    }
}
