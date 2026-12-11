using System.Text.Json.Nodes;
using Theseus.Core.AgentTime;
using Theseus.Core.Attention;
using Theseus.Core.Domain;

namespace Theseus.Tests.AgentTime;

/// <summary>Figures per card and per ticket per day: sleep, local days, tickets, estimate, attended time.</summary>
[TestFixture]
public class AgentTimeServiceTests
{
    private static readonly DateOnly Day = DateOnly.FromDateTime(TimeLines.Start.UtcDateTime);

    private TimeBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new TimeBed();

    [TearDown]
    public async Task TearDown() => await _bed.DisposeAsync();

    [Test]
    public async Task Refresh_TakesASleepIntervalOutOfTheTurnAndTheSubAgentItOverlaps()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.Assistant(60), TimeLines.TurnDuration(120, 120));
        _bed.WriteSubAgent(TimeBed.SessionA, "a1a1a1a1a1a1a1a1a", null, true,
            TimeLines.Prompt(10), TimeLines.Assistant(11, ("Write", "<root>/a.cs", null)), TimeLines.ToolResult(110));
        _bed.WriteSleep(TimeLines.At(30), TimeLines.At(90));
        _bed.WriteSleep(TimeLines.At(300), TimeLines.At(400));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(figures.Sources.Select(source => source.Seconds), Is.EqualTo(new[] { 60d * 60, 40d * 60 }));
        Assert.That(figures.AgentTotalSeconds, Is.EqualTo(100 * 60));
    }

    [Test]
    public async Task Refresh_SubtractsNothingWithoutASleepFile()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.Assistant(60), TimeLines.TurnDuration(120, 120));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(figures.AgentTotalSeconds, Is.EqualTo(120 * 60));
    }

    [Test]
    public async Task Refresh_ReadsSleepIntervalsAddedSinceTheLastRefresh()
    {
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA);
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.Assistant(60), TimeLines.TurnDuration(120, 120));
        _bed.WriteSleep(TimeLines.At(30), TimeLines.At(60));
        double before = (await _bed.FiguresAsync(card)).AgentTotalSeconds;

        _bed.WriteSleep(TimeLines.At(60), TimeLines.At(90));
        double after = (await _bed.FiguresAsync(card)).AgentTotalSeconds;

        Assert.That((before, after), Is.EqualTo((90d * 60, 60d * 60)));
    }

    [Test]
    public void Refresh_RefusesASleepFileWithALineThatIsNotAnInterval()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1));
        Directory.CreateDirectory(Path.GetDirectoryName(_bed.SleepFile)!);
        File.WriteAllText(_bed.SleepFile, "{\"start\":\"yesterday\"}\n");

        Assert.That(async () => await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA)),
            Throws.TypeOf<InvalidDataException>().With.Message.Contains(_bed.SleepFile));
    }

    [Test]
    public async Task Refresh_ExcludesASilenceOverTheLimitAndReportsItsSize()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(10), TimeLines.ToolResult(10 + (6 * 60)));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.Multiple(() =>
        {
            Assert.That(figures.AgentTotalSeconds, Is.EqualTo(10d * 60));
            Assert.That(figures.Silences.Select(silence => (silence.Span, silence.Seconds, silence.Source.AgentId)), Is.EqualTo(new[]
            {
                (new UtcSpan(TimeLines.At(10), TimeLines.At(370)), 360d * 60, (string?)null),
            }));
            Assert.That((figures.ExcludedTotalSeconds, figures.ExcludedTodaySeconds, figures.SilenceLimit),
                Is.EqualTo((360d * 60, 360d * 60, TimeSpan.FromHours(1))));
            Assert.That(figures.Sources.Single().ExcludedSeconds, Is.EqualTo(360d * 60));
        });
    }

    [Test]
    public async Task Refresh_ReportsAnExcludedSilenceOfASubAgentOnItsSource()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(30, 30));
        _bed.WriteSubAgent(TimeBed.SessionA, "a1a1a1a1a1a1a1a1a", null, true,
            TimeLines.Prompt(10), TimeLines.Assistant(11, ("Write", "<root>/a.cs", null)), TimeLines.ToolResult(200), TimeLines.Assistant(205));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(figures.Sources.Select(source => (source.Source.AgentId, source.Seconds, source.Excluded.Count, source.ExcludedSeconds)),
            Is.EqualTo(new[] { ((string?)null, 30d * 60, 0, 0d), ("a1a1a1a1a1a1a1a1a", 6d * 60, 1, 189d * 60) }));
        Assert.That(figures.AgentTotalSeconds, Is.EqualTo(36d * 60));
    }

    [Test]
    public async Task Refresh_CountsASilenceThatRecordedSleepCoversEntirelyAsAnyOtherTimeBetweenLines()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(10), TimeLines.ToolResult(190), TimeLines.Assistant(200));
        _bed.WriteSleep(TimeLines.At(10), TimeLines.At(190));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That((figures.AgentTotalSeconds, figures.Silences.Count), Is.EqualTo((20d * 60, 0)));
    }

    [Test]
    public async Task Refresh_CountsTheAwakePartOfASilenceThatSleepBringsWithinTheLimit()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(10), TimeLines.ToolResult(190), TimeLines.Assistant(200));
        _bed.WriteSleep(TimeLines.At(20), TimeLines.At(170));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That((figures.AgentTotalSeconds, figures.Silences.Count), Is.EqualTo(((20d + 30) * 60, 0)),
            "thirty minutes awake between the two lines is within the hour");
    }

    [Test]
    public async Task Refresh_ExcludesOnlyTheAwakePartOfASilenceThatSleepCoversPartly()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(10), TimeLines.ToolResult(190), TimeLines.Assistant(200));
        _bed.WriteSleep(TimeLines.At(20), TimeLines.At(60));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That((figures.AgentTotalSeconds, figures.Silences.Count, figures.ExcludedTotalSeconds),
            Is.EqualTo((20d * 60, 1, 140d * 60)));
        Assert.That(figures.Silences.Single().Span, Is.EqualTo(new UtcSpan(TimeLines.At(10), TimeLines.At(190))));
    }

    [Test]
    public async Task Refresh_ExcludesTheWholeOfASilenceNoSleepCovers()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(10), TimeLines.ToolResult(190), TimeLines.Assistant(200));
        _bed.WriteSleep(TimeLines.At(300), TimeLines.At(400));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That((figures.AgentTotalSeconds, figures.Silences.Count, figures.ExcludedTotalSeconds),
            Is.EqualTo((20d * 60, 1, 180d * 60)));
    }

    [Test]
    public async Task Refresh_CreditsASessionSilenceItsSubAgentWasActiveThroughout()
    {
        WriteSessionSilentFrom10To190(TimeBed.SessionA);
        _bed.WriteSubAgent(TimeBed.SessionA, "a1a1a1a1a1a1a1a1a", null, true, AgentLines(10, 50, 90, 130, 170, 190));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That((SessionSeconds(figures), figures.Silences.Count, figures.AgentTotalSeconds),
            Is.EqualTo((200d * 60, 0, (200d + 180) * 60)), "the session in full, the counted sub-agent on top");
    }

    [Test]
    public async Task Refresh_ExcludesTheRestOfASessionSilenceFromWhenItsSubAgentStopped()
    {
        WriteSessionSilentFrom10To190(TimeBed.SessionA);
        _bed.WriteSubAgent(TimeBed.SessionA, "a1a1a1a1a1a1a1a1a", null, true, AgentLines(10, 40));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(SessionSeconds(figures), Is.EqualTo((20d + 30) * 60));
        Assert.That(SessionSilences(figures), Is.EqualTo(new[] { (new UtcSpan(TimeLines.At(40), TimeLines.At(190)), 150d * 60) }));
    }

    [Test]
    public async Task Refresh_ExcludesTheStartOfASessionSilenceBeforeItsSubAgentBegan()
    {
        WriteSessionSilentFrom10To190(TimeBed.SessionA);
        _bed.WriteSubAgent(TimeBed.SessionA, "a1a1a1a1a1a1a1a1a", null, true, AgentLines(150, 190));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(SessionSeconds(figures), Is.EqualTo((20d + 40) * 60));
        Assert.That(SessionSilences(figures), Is.EqualTo(new[] { (new UtcSpan(TimeLines.At(10), TimeLines.At(150)), 140d * 60) }));
    }

    [Test]
    public async Task Refresh_JudgesEachPieceASubAgentLeavesOfASessionSilenceOnItsOwn()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(10), TimeLines.ToolResult(250), TimeLines.Assistant(260));
        _bed.WriteSubAgent(TimeBed.SessionA, "a1a1a1a1a1a1a1a1a", null, true, AgentLines(30, 70, 110, 150));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(SessionSeconds(figures), Is.EqualTo((20d + 20 + 120) * 60), "the twenty minutes before the sub-agent is within the hour");
        Assert.That(SessionSilences(figures), Is.EqualTo(new[] { (new UtcSpan(TimeLines.At(150), TimeLines.At(250)), 100d * 60) }));
    }

    [Test]
    public async Task Refresh_CreditsASessionSilenceTwoSubAgentsCoverBetweenThem()
    {
        WriteSessionSilentFrom10To190(TimeBed.SessionA);
        _bed.WriteSubAgent(TimeBed.SessionA, "a1a1a1a1a1a1a1a1a", null, true, AgentLines(10, 50, 100));
        _bed.WriteSubAgent(TimeBed.SessionA, "b2b2b2b2b2b2b2b2b", null, true, AgentLines(90, 130, 170, 190));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That((SessionSeconds(figures), figures.Silences.Count), Is.EqualTo((200d * 60, 0)));
    }

    [Test]
    public async Task Refresh_CreditsASessionSilenceASubAgentThatOnlyReadCovers()
    {
        WriteSessionSilentFrom10To190(TimeBed.SessionA);
        _bed.WriteSubAgent(TimeBed.SessionA, "a1a1a1a1a1a1a1a1a", null, true,
            TimeLines.Prompt(10), TimeLines.Assistant(50), TimeLines.Assistant(90), TimeLines.Assistant(130), TimeLines.Assistant(170),
            TimeLines.Assistant(190));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That((SessionSeconds(figures), figures.Silences.Count, figures.AgentTotalSeconds),
            Is.EqualTo((200d * 60, 0, 200d * 60)), "the sub-agent that only read keeps the session alive but is not added");
        Assert.That(figures.Sources.Single(source => source.Source.IsSubAgent).Source.Counted, Is.False);
    }

    [Test]
    public async Task Refresh_DoesNotLetAnotherSessionsSubAgentCoverASessionSilence()
    {
        _bed.AddRun(TimeBed.Card, TimeBed.SessionB, TimeLines.At(-5));
        WriteSessionSilentFrom10To190(TimeBed.SessionA);
        _bed.WriteSession(TimeBed.SessionB, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(5, 5));
        _bed.WriteSubAgent(TimeBed.SessionB, "b2b2b2b2b2b2b2b2b", null, true, AgentLines(10, 50, 90, 130, 170, 190));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(figures.Silences.Select(silence => (silence.Source.SessionId, silence.Source.AgentId, silence.Span)), Is.EqualTo(new[]
        {
            (TimeBed.SessionA, (string?)null, new UtcSpan(TimeLines.At(10), TimeLines.At(190))),
        }));
    }

    [Test]
    public async Task Refresh_CreditsWhatASubAgentAndSleepTogetherBringWithinTheLimit()
    {
        WriteSessionSilentFrom10To190(TimeBed.SessionA);
        _bed.WriteSubAgent(TimeBed.SessionA, "a1a1a1a1a1a1a1a1a", null, true, AgentLines(10, 40, 70));
        _bed.WriteSleep(TimeLines.At(100), TimeLines.At(170));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That((SessionSeconds(figures), figures.Silences.Count), Is.EqualTo(((20d + 60 + 50) * 60, 0)),
            "fifty minutes awake after the sub-agent stopped is within the hour");
    }

    [Test]
    public async Task Refresh_KeepsASubAgentsOwnSilenceAndExcludesTheSameStretchFromTheSession()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(10), TimeLines.ToolResult(250), TimeLines.Assistant(260));
        _bed.WriteSubAgent(TimeBed.SessionA, "a1a1a1a1a1a1a1a1a", null, true, AgentLines(10, 40, 180, 220, 250));

        CardTimeFigures figures = await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        Assert.That(figures.Silences.Select(silence => (silence.Source.AgentId, silence.Span)), Is.EquivalentTo(new[]
        {
            ((string?)null, new UtcSpan(TimeLines.At(40), TimeLines.At(180))),
            ("a1a1a1a1a1a1a1a1a", new UtcSpan(TimeLines.At(40), TimeLines.At(180))),
        }));
        Assert.That(SessionSeconds(figures), Is.EqualTo((20d + 30 + 70) * 60));
    }

    [Test]
    public async Task Table_SplitsASessionSilenceItsSubAgentCoveredAtLocalMidnight()
    {
        await using TimeBed bed = new(TimeZoneInfo.CreateCustomTimeZone("plus-two", TimeSpan.FromHours(2), "plus-two", "plus-two"));
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA, "KEY-1");

        // Local midnight two hours east is 22:00 UTC, 780 minutes after the start.
        bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(700), TimeLines.Assistant(710), TimeLines.ToolResult(850), TimeLines.Assistant(860));
        bed.WriteSubAgent(TimeBed.SessionA, "a1a1a1a1a1a1a1a1a", null, true, AgentLines(710, 750, 790, 830, 850));
        bed.Clock.UtcNow = TimeLines.At(900);
        await bed.FiguresAsync(card);

        IReadOnlyList<TicketDay> table = await bed.Service.TableAsync(Day, Day.AddDays(1), toNow: true, CancellationToken.None);

        Assert.That(table.Select(cell => (cell.Day, cell.AgentSeconds, cell.ExcludedSeconds, cell.ExcludedSilences)), Is.EqualTo(new[]
        {
            (Day.AddDays(1), (70d + 10 + 70) * 60, 0d, 0), (Day, (10d + 70 + 70) * 60, 0d, 0),
        }), "the session's eighty minutes and the sub-agent's seventy on each side of midnight");
    }

    [Test]
    public async Task Refresh_RefusesAMeasurementWrittenInTheEarlierShapeAndNamesIt()
    {
        await _bed.Store.WriteAsync(TimeBed.Card, AgentTimeTracker.Section,
            new JsonObject { ["sessions"] = new JsonObject() }, CancellationToken.None);

        Assert.That(async () => await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA)),
            Throws.TypeOf<InvalidDataException>().With.Message.Contains($"{AgentTimeTracker.Section} section of card {TimeBed.Card}")
                .And.Message.Contains("schemaVersion 0"));
    }

    [Test]
    public async Task Table_SplitsAnExcludedSilenceAtLocalMidnightAndCountsItOnEachDay()
    {
        await using TimeBed bed = new(TimeZoneInfo.CreateCustomTimeZone("plus-two", TimeSpan.FromHours(2), "plus-two", "plus-two"));
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA, "KEY-1");

        // Local midnight two hours east is 22:00 UTC, 780 minutes after the start.
        bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(700), TimeLines.Assistant(710), TimeLines.ToolResult(850), TimeLines.Assistant(860));
        bed.Clock.UtcNow = TimeLines.At(900);
        await bed.FiguresAsync(card);

        IReadOnlyList<TicketDay> table = await bed.Service.TableAsync(Day, Day.AddDays(1), toNow: true, CancellationToken.None);

        Assert.That(table.Select(cell => (cell.Day, cell.AgentSeconds, cell.ExcludedSeconds, cell.ExcludedSilences)), Is.EqualTo(new[]
        {
            (Day.AddDays(1), 10d * 60, 70d * 60, 1), (Day, 10d * 60, 70d * 60, 1),
        }));
    }

    [Test]
    public async Task Table_SplitsATurnAtLocalMidnight()
    {
        await using TimeBed bed = new(TimeZoneInfo.CreateCustomTimeZone("plus-two", TimeSpan.FromHours(2), "plus-two", "plus-two"));
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA, "KEY-1");

        // 21:30 to 22:30 UTC is 23:30 to 00:30 two hours east.
        bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(750), TimeLines.Assistant(751), TimeLines.TurnDuration(810, 60));
        bed.Clock.UtcNow = TimeLines.At(840);
        CardTimeFigures figures = await bed.FiguresAsync(card);

        IReadOnlyList<TicketDay> table = await bed.Service.TableAsync(Day, Day.AddDays(1), toNow: true, CancellationToken.None);

        Assert.That(table.Select(cell => (cell.Ticket, cell.Day, cell.AgentSeconds)), Is.EqualTo(new[]
        {
            ("KEY-1", Day.AddDays(1), 30d * 60), ("KEY-1", Day, 30d * 60),
        }));
        Assert.That((figures.AgentTodaySeconds, figures.AgentTotalSeconds), Is.EqualTo((30d * 60, 60d * 60)),
            "today is the local day the clock is in");
    }

    [Test]
    public async Task Table_KeepsEarlierTimeOnTheEarlierTicketWhenTheTicketChanges()
    {
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA, "KEY-1", "KEY-2");
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(60, 60));
        _bed.Clock.UtcNow = TimeLines.At(20);
        await _bed.FiguresAsync(card);

        _bed.Clock.UtcNow = TimeLines.At(40);
        await _bed.Service.SetTicketAsync(TimeBed.Card, "other-9", "KEY-1", CancellationToken.None);

        _bed.Clock.UtcNow = TimeLines.At(90);
        CardTimeFigures figures = await _bed.FiguresAsync(card);
        IReadOnlyList<TicketDay> table = await _bed.Service.TableAsync(Day, Day, toNow: true, CancellationToken.None);

        Assert.That(table.Select(cell => (cell.Ticket, cell.AgentSeconds)), Is.EquivalentTo(new[]
        {
            ("KEY-1", 40d * 60), ("other-9", 20d * 60),
        }));
        Assert.That(figures.Data.TicketHistory, Is.EqualTo(new[]
        {
            new TicketChange(TimeLines.At(20), "KEY-1", false), new TicketChange(TimeLines.At(40), "other-9", true),
        }));
        Assert.That(figures.Data.CurrentTicket, Is.EqualTo("other-9"));
    }

    [Test]
    public async Task Refresh_MovesTheTicketWhenTheCardsFirstIssueKeyChangesAndTheOwnerHasNotChosenOne()
    {
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(60, 60));
        _bed.Clock.UtcNow = TimeLines.At(10);
        await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA));

        _bed.Clock.UtcNow = TimeLines.At(45);
        await _bed.FiguresAsync(TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA, "KEY-7"));
        IReadOnlyList<TicketDay> table = await _bed.Service.TableAsync(Day, Day, toNow: true, CancellationToken.None);

        Assert.That(table.Select(cell => (cell.Ticket, cell.AgentSeconds)), Is.EquivalentTo(new[]
        {
            ((string?)null, 45d * 60), ("KEY-7", 15d * 60),
        }), "time before the card had a ticket stays under no ticket");
    }

    [Test]
    public async Task SetTicket_WithNullGoesBackToTheCardsFirstIssueKeyFromNow()
    {
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA, "KEY-1");
        _bed.Clock.UtcNow = TimeLines.At(0);
        await _bed.FiguresAsync(card);
        _bed.Clock.UtcNow = TimeLines.At(10);
        await _bed.Service.SetTicketAsync(TimeBed.Card, "KEY-5", "KEY-1", CancellationToken.None);
        _bed.Clock.UtcNow = TimeLines.At(20);
        await _bed.Service.SetTicketAsync(TimeBed.Card, null, "KEY-1", CancellationToken.None);

        CardTimeData data = (await _bed.FiguresAsync(card)).Data;

        Assert.That(data.TicketHistory.Select(change => (change.AtUtc, change.Ticket, change.SetByOwner)), Is.EqualTo(new[]
        {
            (TimeLines.At(0), "KEY-1", false), (TimeLines.At(10), "KEY-5", true), (TimeLines.At(20), "KEY-1", false),
        }));
        Assert.That(data.OwnerTicket, Is.Null);
    }

    [Test]
    public async Task Refresh_ShowsTheEstimateAgainstActual()
    {
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA);
        _bed.WriteSession(TimeBed.SessionA, TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.Assistant(45), TimeLines.TurnDuration(90, 90));
        CardTimeFigures none = await _bed.FiguresAsync(card);

        await _bed.Service.SetEstimateAsync(TimeBed.Card, 2, CancellationToken.None);
        CardTimeFigures under = await _bed.FiguresAsync(card);

        await _bed.Service.SetEstimateAsync(TimeBed.Card, 1.25, CancellationToken.None);
        CardTimeFigures over = await _bed.FiguresAsync(card);

        Assert.Multiple(() =>
        {
            Assert.That((none.RemainingSeconds, none.OverEstimate), Is.EqualTo(((double?)null, false)));
            Assert.That((under.RemainingSeconds, under.OverEstimate), Is.EqualTo(((double?)30 * 60, false)));
            Assert.That((over.RemainingSeconds, over.OverEstimate), Is.EqualTo(((double?)-15 * 60, true)));
        });
    }

    [Test]
    public void SetEstimate_RefusesANegativeEstimate()
    {
        Assert.That(async () => await _bed.Service.SetEstimateAsync(TimeBed.Card, -1, CancellationToken.None),
            Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public async Task Refresh_ReadsAttendedTimeForTheCardAndOnlyWhatWasAppended()
    {
        Workstream card = TimeBed.CardOf(TimeBed.Card, TimeBed.SessionA, "KEY-1");
        _bed.Clock.UtcNow = TimeLines.At(100);
        _bed.WriteAttention(
            new AttentionInterval(AttentionKind.Attended, TimeBed.Card, TimeLines.At(0), TimeLines.At(10)),
            new AttentionInterval(AttentionKind.Machine, TimeBed.Card, TimeLines.At(0), TimeLines.At(50)),
            new AttentionInterval(AttentionKind.Attended, "another-card", TimeLines.At(10), TimeLines.At(30)),
            new AttentionInterval(AttentionKind.Attended, TimeBed.Card, TimeLines.At(-2000), TimeLines.At(-1995)));
        CardTimeFigures first = await _bed.FiguresAsync(card);

        _bed.WriteAttention(new AttentionInterval(AttentionKind.Attended, TimeBed.Card, TimeLines.At(40), TimeLines.At(47)));
        File.AppendAllText(_bed.Paths.AttentionFile, "{\"kind\":\"Attended\",\"workstream\":\"sample-card\",\"start\":");
        CardTimeFigures second = await _bed.FiguresAsync(card);
        IReadOnlyList<TicketDay> table = await _bed.Service.TableAsync(Day, Day, toNow: true, CancellationToken.None);

        Assert.That((first.AttendedTodaySeconds, first.AttendedTotalSeconds), Is.EqualTo((10d * 60, 15d * 60)));
        Assert.That((second.AttendedTodaySeconds, second.AttendedTotalSeconds), Is.EqualTo((17d * 60, 22d * 60)),
            "the line still being written is left for the next read");
        Assert.That(table.Single().AttendedSeconds, Is.EqualTo(17 * 60));
        Assert.That(second.AgentTotalSeconds, Is.Zero, "attended time is never added to agent time");
    }

    [Test]
    public void Awake_CutsEverySleepOutOfAStretch()
    {
        UtcSpan span = new(TimeLines.At(0), TimeLines.At(100));
        UtcSpan[] sleeps =
        [
            new(TimeLines.At(-20), TimeLines.At(10)), new(TimeLines.At(30), TimeLines.At(40)), new(TimeLines.At(90), TimeLines.At(200)),
        ];

        Assert.That(TimeArithmetic.Awake(span, sleeps), Is.EqualTo(new[]
        {
            new UtcSpan(TimeLines.At(10), TimeLines.At(30)), new UtcSpan(TimeLines.At(40), TimeLines.At(90)),
        }));
    }

    private void WriteSessionSilentFrom10To190(string sessionId) =>
        _bed.WriteSession(sessionId, TimeLines.Prompt(0), TimeLines.Assistant(10), TimeLines.ToolResult(190), TimeLines.Assistant(200));

    /// <summary>A counted sub-agent: a prompt at the first minute, a write a minute later, then a line at each other minute.</summary>
    private static string[] AgentLines(double first, params double[] then) =>
    [
        TimeLines.Prompt(first), TimeLines.Assistant(first + 1, ("Write", "<root>/a.cs", null)), .. then.Select(minutes => TimeLines.Assistant(minutes)),
    ];

    private static double SessionSeconds(CardTimeFigures figures) =>
        figures.Sources.Where(source => !source.Source.IsSubAgent).Sum(source => source.Seconds);

    private static IEnumerable<(UtcSpan Span, double Seconds)> SessionSilences(CardTimeFigures figures) =>
        figures.Silences.Where(silence => !silence.Source.IsSubAgent).Select(silence => (silence.Span, silence.Seconds));

    [TestCase(0, "0s")]
    [TestCase(45, "45s")]
    [TestCase(12 * 60, "12m")]
    [TestCase((3 * 3600) + (10 * 60), "3h 10m")]
    [TestCase(8 * 3600, "8h")]
    [TestCase(-((2 * 3600) + (5 * 60)), "2h 05m")]
    public void Text_ShowsADurationCompactly(double seconds, string expected)
    {
        Assert.That(TimeArithmetic.Text(seconds), Is.EqualTo(expected));
    }
}
