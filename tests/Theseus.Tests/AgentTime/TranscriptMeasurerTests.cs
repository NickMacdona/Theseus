using Theseus.Core.AgentTime;
using Theseus.Core.Features;
using Theseus.Core.Transcripts;

namespace Theseus.Tests.AgentTime;

/// <summary>The measuring rules, on synthetic lines with no file and no clock.</summary>
[TestFixture]
public class TranscriptMeasurerTests
{
    private static readonly TimeSpan Limit = AgentTimeRules.Default.SilenceLimit;

    [Test]
    public void Apply_SumsTheDurationsOfASessionsTurns()
    {
        SessionMeasurement session = Measure(
            TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.ToolResult(4), TimeLines.TurnDuration(5, 5),
            TimeLines.Prompt(30), TimeLines.Assistant(31), TimeLines.TurnDuration(42, 12),
            TimeLines.Prompt(60), TimeLines.Assistant(60.5), TimeLines.TurnDuration(61, 1));

        Assert.That(Minutes(session), Is.EqualTo(18).Within(0.001));
        Assert.That(session.Spans.Closed, Has.Count.EqualTo(3));
        Assert.That(session.Spans.Silences, Is.Empty);
    }

    [Test]
    public void Apply_UsesTheDurationLineRatherThanTheTimestampsWhenBothArePresent()
    {
        SessionMeasurement session = Measure(TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(10, 7));

        Assert.That(session.Spans.Closed.Single(), Is.EqualTo(new UtcSpan(TimeLines.At(3), TimeLines.At(10))));
    }

    [Test]
    public void Apply_TimesARunningTurnFromItsFirstLineToItsLast()
    {
        SessionMeasurement session = Measure(TimeLines.Prompt(0), TimeLines.Assistant(2), TimeLines.ToolResult(9));

        Assert.That(Minutes(session), Is.EqualTo(9).Within(0.001));
        Assert.That(session.Spans.OpenStart, Is.EqualTo(TimeLines.At(0)), "the turn is still open");
    }

    [Test]
    public void Apply_TimesAnInterruptedTurnFromItsFirstLineToItsLastAndStartsTheNextAtItsPrompt()
    {
        SessionMeasurement session = Measure(
            TimeLines.Prompt(0), TimeLines.Assistant(3), TimeLines.ToolResult(8),
            TimeLines.Prompt(50, "[Request interrupted by user]"),
            TimeLines.Prompt(120), TimeLines.Assistant(121), TimeLines.TurnDuration(126, 6));

        Assert.That(session.Spans.All(), Is.EqualTo(new[]
        {
            new UtcSpan(TimeLines.At(0), TimeLines.At(8)),
            new UtcSpan(TimeLines.At(120), TimeLines.At(126)),
        }));
    }

    [Test]
    public void Apply_CountsATurnThatSpansACompactionOnceAndWhole()
    {
        SessionMeasurement session = Measure(
            TimeLines.Prompt(0), TimeLines.Assistant(10),
            TimeLines.CompactBoundary(20), TimeLines.CompactSummary(21),
            TimeLines.Assistant(25), TimeLines.TurnDuration(40, 40));

        Assert.That(session.Spans.All(), Is.EqualTo(new[] { new UtcSpan(TimeLines.At(0), TimeLines.At(40)) }));
    }

    [Test]
    public void Apply_KeepsARunningTurnOpenAcrossACompaction()
    {
        SessionMeasurement session = Measure(
            TimeLines.Prompt(0), TimeLines.Assistant(10),
            TimeLines.CompactBoundary(20), TimeLines.CompactSummary(21), TimeLines.Assistant(25));

        Assert.That(session.Spans.All(), Is.EqualTo(new[] { new UtcSpan(TimeLines.At(0), TimeLines.At(25)) }));
    }

    [Test]
    public void Apply_DoesNotStartATurnAtACompactionSummaryOrAtInjectedText()
    {
        SessionMeasurement session = Measure(
            TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(2, 2),
            TimeLines.CompactBoundary(30), TimeLines.CompactSummary(31), TimeLines.Meta(32), TimeLines.Bookkeeping(200));

        Assert.That(Minutes(session), Is.EqualTo(2).Within(0.001));
        Assert.That(session.Spans.OpenStart, Is.Null);
    }

    [Test]
    public void Apply_CountsATurnOnceWhenAPromptTypedMidTurnSplitsItsLines()
    {
        SessionMeasurement session = Measure(
            TimeLines.Prompt(0), TimeLines.Assistant(5),
            TimeLines.Prompt(6, "A prompt queued while the turn ran."),
            TimeLines.Assistant(9), TimeLines.TurnDuration(10, 10));

        Assert.That(session.Spans.All(), Is.EqualTo(new[] { new UtcSpan(TimeLines.At(0), TimeLines.At(10)) }));
    }

    [Test]
    public void Apply_CountsRedeliveredLinesOnce()
    {
        string[] lines = [TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(5, 5), TimeLines.Prompt(9), TimeLines.Assistant(12)];
        SessionMeasurement session = Measure(lines);

        foreach (TranscriptLine line in TimeLines.Parse(lines))
        {
            Assert.That(TranscriptMeasurer.Apply(session, TimeLine.OfSession(line), Limit), Is.False);
        }

        Assert.That(Minutes(session), Is.EqualTo(8).Within(0.001));
    }

    [Test]
    public void Apply_CreditsNothingForASilenceOverTheLimitAndRecordsIt()
    {
        SessionMeasurement session = Measure(
            TimeLines.Prompt(0), TimeLines.Assistant(10),
            TimeLines.ToolResult(10 + (9 * 60)), TimeLines.Assistant(15 + (9 * 60)));

        Assert.That(session.Spans.All(), Is.EqualTo(new[]
        {
            new UtcSpan(TimeLines.At(0), TimeLines.At(10)), new UtcSpan(TimeLines.At(10 + (9 * 60)), TimeLines.At(15 + (9 * 60))),
        }));
        Assert.That(session.Spans.Silences, Is.EqualTo(new[] { new UtcSpan(TimeLines.At(10), TimeLines.At(10 + (9 * 60))) }));
    }

    [TestCase(59.9, true)]
    [TestCase(60, true)]
    [TestCase(60.1, false)]
    [TestCase(61, false)]
    public void Apply_CreditsASilenceUpToTheLimitAndNothingPastIt(double silenceMinutes, bool credited)
    {
        SessionMeasurement session = Measure(
            TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.ToolResult(1 + silenceMinutes), TimeLines.Assistant(2 + silenceMinutes));

        Assert.That(Minutes(session), Is.EqualTo(2 + (credited ? silenceMinutes : 0)).Within(0.001));
        Assert.That(session.Spans.Silences, Has.Count.EqualTo(credited ? 0 : 1));
    }

    [Test]
    public void Apply_RecordsEachOfSeveralSilencesInOneTurn()
    {
        SessionMeasurement session = Measure(
            TimeLines.Prompt(0), TimeLines.Assistant(5), TimeLines.ToolResult(100), TimeLines.Assistant(110),
            TimeLines.ToolResult(300), TimeLines.Assistant(305));

        Assert.That(session.Spans.All(), Is.EqualTo(new[]
        {
            new UtcSpan(TimeLines.At(0), TimeLines.At(5)), new UtcSpan(TimeLines.At(100), TimeLines.At(110)),
            new UtcSpan(TimeLines.At(300), TimeLines.At(305)),
        }));
        Assert.That(session.Spans.Silences, Is.EqualTo(new[]
        {
            new UtcSpan(TimeLines.At(5), TimeLines.At(100)), new UtcSpan(TimeLines.At(110), TimeLines.At(300)),
        }));
    }

    [Test]
    public void Apply_KeepsTheStretchesEitherSideWhenATurnsOwnDurationSpansASilence()
    {
        SessionMeasurement session = Measure(
            TimeLines.Prompt(0), TimeLines.Assistant(10),
            TimeLines.ToolResult(10 + (9 * 60)), TimeLines.TurnDuration(20 + (9 * 60), 20 + (9 * 60)));

        Assert.That(session.Spans.All(), Is.EqualTo(new[]
        {
            new UtcSpan(TimeLines.At(0), TimeLines.At(10)), new UtcSpan(TimeLines.At(10 + (9 * 60)), TimeLines.At(20 + (9 * 60))),
        }), "the duration includes the silence, so it is not used");
        Assert.That(session.Spans.Silences, Has.Count.EqualTo(1));
    }

    [Test]
    public void Apply_CreditsNothingForASubAgentsSilenceOverTheLimit()
    {
        SubAgentMeasurement agent = MeasureAgent(
            TimeLines.Prompt(0), TimeLines.Assistant(5, ("Write", "<root>/a.cs", null)), TimeLines.ToolResult(200), TimeLines.Assistant(210));

        Assert.That(agent.Spans.All(), Is.EqualTo(new[]
        {
            new UtcSpan(TimeLines.At(0), TimeLines.At(5)), new UtcSpan(TimeLines.At(200), TimeLines.At(210)),
        }));
        Assert.That(agent.Spans.Silences, Is.EqualTo(new[] { new UtcSpan(TimeLines.At(5), TimeLines.At(200)) }));
    }

    [Test]
    public void Apply_DoesNotCountLinesAForkedSessionInherited()
    {
        SessionMeasurement session = new() { SessionId = "fork", CountFromUtc = TimeLines.At(100) };

        Apply(session,
            TimeLines.Prompt(0), TimeLines.Assistant(1), TimeLines.TurnDuration(30, 30),
            TimeLines.Prompt(101), TimeLines.Assistant(102), TimeLines.TurnDuration(111, 10));

        Assert.That(session.Spans.All(), Is.EqualTo(new[] { new UtcSpan(TimeLines.At(101), TimeLines.At(111)) }));
    }

    [Test]
    public void Apply_CountsASubAgentThatWroteAFileAndSaysWhichCallMadeItCount()
    {
        SubAgentMeasurement agent = MeasureAgent(
            TimeLines.Prompt(0), TimeLines.Assistant(1, ("Read", "<root>/widget.cs", null)),
            TimeLines.Assistant(5, ("Edit", "<root>/widget.cs", null)), TimeLines.Assistant(20, ("Write", "<root>/other.cs", null)));

        Assert.That(agent.Reason, Is.EqualTo(new CountedReason(CountedReason.WroteFile, "Edit", "<root>/widget.cs", TimeLines.At(5))));
        Assert.That(agent.Reason!.Describe(), Is.EqualTo("wrote a file: Edit <root>/widget.cs"));
        Assert.That(agent.Spans.All(), Is.EqualTo(new[] { new UtcSpan(TimeLines.At(0), TimeLines.At(20)) }),
            "the whole span counts, not only what follows the first write");
    }

    [Test]
    public void Apply_CountsASubAgentThatRanATestCommand()
    {
        SubAgentMeasurement agent = MeasureAgent(
            TimeLines.Prompt(0), TimeLines.Assistant(1, ("Bash", null, "git status")),
            TimeLines.Assistant(3, ("Bash", null, "cd src && dotnet test --nologo")), TimeLines.ToolResult(15));

        Assert.That(agent.Reason?.Kind, Is.EqualTo(CountedReason.RanBuildOrTest));
        Assert.That(agent.Reason!.Describe(), Is.EqualTo("ran a build or test: Bash `cd src && dotnet test --nologo`"));
    }

    [Test]
    public void Apply_DoesNotCountASubAgentThatOnlyReadAndSearched()
    {
        SubAgentMeasurement agent = MeasureAgent(
            TimeLines.Prompt(0), TimeLines.Assistant(1, ("Read", "<root>/widget.cs", null), ("Grep", null, null)),
            TimeLines.Assistant(4, ("Bash", null, "git log --oneline"), ("WebFetch", null, null)), TimeLines.ToolResult(9));

        Assert.That(agent.Reason, Is.Null);
        Assert.That(TimeArithmetic.Seconds(agent.Spans.All()), Is.EqualTo(9 * 60));
    }

    [TestCase("dotnet build Sample.slnx", true)]
    [TestCase("npm run build", true)]
    [TestCase("pnpm test", true)]
    [TestCase("yarn run build", true)]
    [TestCase("python -m pytest tests", true)]
    [TestCase("cargo test --all", true)]
    [TestCase("go build ./...", true)]
    [TestCase("make", true)]
    [TestCase("cd build && make all", true)]
    [TestCase("msbuild Sample.sln", true)]
    [TestCase("npx vitest run", true)]
    [TestCase("npx playwright test", true)]
    [TestCase("echo make sure it works", false)]
    [TestCase("dotnet --info", false)]
    [TestCase("ls -la", false)]
    public void Qualifies_MatchesTheDefaultBuildAndTestPatterns(string command, bool expected)
    {
        CountedReason? reason = AgentTimeRules.Default.Qualifies(new ToolCall("tool-1", "Bash", null, command), null);

        Assert.That(reason is not null, Is.EqualTo(expected));
    }

    [Test]
    public void Qualifies_TakesToolNamesAndPatternsFromTheSettings()
    {
        AgentTimeRules rules = AgentTimeRules.Create(
            new TimeSettings { WriteTools = ["Patch"], ShellTools = ["Run"], BuildTestPatterns = ["^verify\\b"] }, "<settings>");

        Assert.Multiple(() =>
        {
            Assert.That(rules.Qualifies(new ToolCall("1", "Patch", "<root>/a.txt", null), null)?.Kind, Is.EqualTo(CountedReason.WroteFile));
            Assert.That(rules.Qualifies(new ToolCall("2", "Run", null, "verify all"), null)?.Kind, Is.EqualTo(CountedReason.RanBuildOrTest));
            Assert.That(rules.Qualifies(new ToolCall("3", "Write", "<root>/a.txt", null), null), Is.Null);
            Assert.That(rules.Qualifies(new ToolCall("4", "Bash", null, "verify all"), null), Is.Null);
        });
    }

    [Test]
    public void Create_RefusesAPatternThatIsNotARegularExpressionAndNamesIt()
    {
        FeatureSettingsException thrown = Assert.Throws<FeatureSettingsException>(() => AgentTimeRules.Create(
            new TimeSettings { BuildTestPatterns = ["\\bmake\\b", "dotnet (build"] }, "<features>/time.json"))!;

        Assert.That(thrown.Message, Does.Contain("'dotnet (build'").And.Contain("<features>/time.json"));
        Assert.That(thrown.Path, Is.EqualTo("<features>/time.json"));
    }

    [Test]
    public void Create_RefusesASilenceLimitThatIsNotPositive()
    {
        Assert.That(() => AgentTimeRules.Create(new TimeSettings { SilenceLimitMinutes = 0 }, "<settings>"),
            Throws.TypeOf<FeatureSettingsException>().With.Message.Contains("silenceLimitMinutes"));
    }

    [Test]
    public void Default_SilenceLimitIsOneHour()
    {
        Assert.That(AgentTimeRules.Default.SilenceLimit, Is.EqualTo(TimeSpan.FromHours(1)));
    }

    [Test]
    public void Read_RefusesASettingsFileThatStillNamesTheOldLongGapHoursAndNamesIt()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"theseus-time-settings-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        try
        {
            File.WriteAllText(Path.Combine(directory, "time.json"), """{"longGapHours":4}""");

            FeatureSettingsException thrown = Assert.Throws<FeatureSettingsException>(
                () => new FeatureSettings(directory).Read<TimeSettings>(TimeSettings.Feature))!;

            Assert.That(thrown.Message, Does.Contain("longGapHours").And.Contain(Path.Combine(directory, "time.json")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static SessionMeasurement Measure(params string[] lines)
    {
        SessionMeasurement session = new() { SessionId = "session" };
        Apply(session, lines);

        return session;
    }

    private static void Apply(SessionMeasurement session, params string[] lines)
    {
        foreach (TranscriptLine line in TimeLines.Parse(lines))
        {
            TranscriptMeasurer.Apply(session, TimeLine.OfSession(line), Limit);
        }
    }

    private static SubAgentMeasurement MeasureAgent(params string[] lines)
    {
        SubAgentMeasurement agent = new() { AgentId = "agent" };

        foreach (TranscriptLine line in TimeLines.Parse([.. lines.Select(line => TimeLines.ForAgent(line, "agent"))]))
        {
            TranscriptMeasurer.Apply(agent, TimeLine.OfSubAgent(line, AgentTimeRules.Default), Limit);
        }

        return agent;
    }

    private static double Minutes(SessionMeasurement session) => TimeArithmetic.Seconds(session.Spans.All()) / 60;
}
