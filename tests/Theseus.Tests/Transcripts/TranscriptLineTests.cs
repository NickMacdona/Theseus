using Theseus.Core.Transcripts;

namespace Theseus.Tests.Transcripts;

[TestFixture]
public class TranscriptLineTests
{
    [Test]
    public void TryParse_ReadsTheConversationFieldsOfAUserLine()
    {
        TranscriptLine line = Parse(TranscriptFixtures.UserPrompt);

        Assert.Multiple(() =>
        {
            Assert.That(line.Type, Is.EqualTo("user"));
            Assert.That(line.Uuid, Is.EqualTo("u-0001"));
            Assert.That(line.ParentUuid, Is.Null);
            Assert.That(line.SessionId, Is.EqualTo(TranscriptFixtures.SessionId));
            Assert.That(line.Cwd, Is.EqualTo(@"C:\work\sample"));
            Assert.That(line.GitBranch, Is.EqualTo("feature/widgets"));
            Assert.That(line.IsSidechain, Is.False);
            Assert.That(line.TimestampUtc, Is.EqualTo(new DateTimeOffset(2026, 1, 2, 3, 4, 5, 678, TimeSpan.Zero)));
        });
    }

    [Test]
    public void TryParse_KeepsTheRawTextSoATokenCanBeFoundWithoutParsingAgain()
    {
        TranscriptLine line = Parse(TranscriptFixtures.UserPrompt);

        Assert.That(line.Text, Is.EqualTo(TranscriptFixtures.UserPrompt));
        Assert.That(line.Text, Does.Contain("[board:card-42]"));
    }

    [Test]
    public void TryParse_ReadsTheModelAndEveryToolCallOfAnAssistantLine()
    {
        TranscriptLine line = Parse(TranscriptFixtures.AssistantToolCalls);

        Assert.That(line.Model, Is.EqualTo("model-large-1"));
        Assert.That(line.ToolCalls, Is.EqualTo(new[]
        {
            new ToolCall("tool-read-1", "Read", @"C:\work\sample\widget.cs", null),
            new ToolCall("tool-bash-1", "Bash", null, "dotnet build"),
            new ToolCall("tool-nb-1", "NotebookEdit", @"C:\work\sample\notes.ipynb", null),
            new ToolCall("tool-grep-1", "Grep", null, null),
        }));
    }

    [Test]
    public void TryParse_ReadsToolResultsAndTheirErrorFlag()
    {
        TranscriptLine line = Parse(TranscriptFixtures.ToolResults);

        Assert.That(line.ToolResults, Is.EqualTo(new[]
        {
            new ToolResult("tool-read-1", false),
            new ToolResult("tool-bash-1", true),
        }));
        Assert.That(line.ToolCalls, Is.Empty);
    }

    [Test]
    public void TryParse_ReadsTheDurationOfATurnDurationLine()
    {
        TranscriptLine line = Parse(TranscriptFixtures.TurnDuration);

        Assert.That(line.Subtype, Is.EqualTo("turn_duration"));
        Assert.That(line.TurnDurationMs, Is.EqualTo(4321));
    }

    [Test]
    public void TryParse_LeavesTheTurnDurationNullOnOtherLines()
    {
        Assert.That(Parse(TranscriptFixtures.CompactBoundary).TurnDurationMs, Is.Null);
    }

    [Test]
    public void TryParse_RecognisesACompactBoundaryAndItsMetadata()
    {
        TranscriptLine line = Parse(TranscriptFixtures.CompactBoundary);

        Assert.That(line.IsCompactBoundary, Is.True);
        Assert.That(line.Compaction, Is.EqualTo(new CompactionMetadata("auto", 150000, 9000)));
    }

    [Test]
    public void TryParse_RecognisesTheSummaryThatFollowsACompaction()
    {
        TranscriptLine line = Parse(TranscriptFixtures.CompactSummary);

        Assert.That(line.IsCompactSummary, Is.True);
        Assert.That(line.IsCompactBoundary, Is.False);
    }

    [Test]
    public void TryParse_ReadsASubAgentLineAsASidechainWithItsAgentId()
    {
        TranscriptLine line = Parse(TranscriptFixtures.SubAgentLine);

        Assert.That(line.IsSidechain, Is.True);
        Assert.That(line.AgentId, Is.EqualTo(TranscriptFixtures.AgentId));
        Assert.That(line.SessionId, Is.EqualTo(TranscriptFixtures.SessionId));
    }

    [Test]
    public void TryParse_PassesAnUnknownTypeThroughWithItsTypeName()
    {
        TranscriptLine line = Parse(TranscriptFixtures.UnknownType);

        Assert.That(line.Type, Is.EqualTo("some-future-record"));
        Assert.That(line.ToolCalls, Is.Empty);
        Assert.That(line.TimestampUtc, Is.Null);
    }

    [Test]
    public void TryParse_PassesABookkeepingLineThroughWithoutConversationFields()
    {
        TranscriptLine line = Parse(TranscriptFixtures.Bookkeeping);

        Assert.That(line.Type, Is.EqualTo("permission-mode"));
        Assert.That(line.Uuid, Is.Null);
    }

    [TestCase("""{"type":"user","message":{"content":"cut off""")]
    [TestCase("not json at all")]
    [TestCase("[1,2,3]")]
    [TestCase("42")]
    public void TryParse_ReturnsNullForALineThatIsNotAJsonObject(string text)
    {
        Assert.That(TranscriptLine.TryParse(text), Is.Null);
    }

    [TestCase("""{"type":7,"uuid":["x"],"timestamp":"yesterday","isSidechain":"yes","message":"text"}""")]
    [TestCase("""{"type":"assistant","message":{"content":[{"type":"tool_use"},{"type":"tool_use","id":1,"name":"X"},"loose",{"type":"tool_result","is_error":true}]}}""")]
    [TestCase("""{"type":"system","subtype":"compact_boundary","compactMetadata":"none"}""")]
    [TestCase("""{"type":"system","subtype":"turn_duration","durationMs":"slow"}""")]
    public void TryParse_ToleratesFieldsOfTheWrongShape(string text)
    {
        TranscriptLine? line = TranscriptLine.TryParse(text);

        Assert.That(line, Is.Not.Null);
        Assert.That(line!.ToolCalls, Is.Empty);
        Assert.That(line.ToolResults, Is.Empty);
        Assert.That(line.TurnDurationMs, Is.Null);
        Assert.That(line.TimestampUtc, Is.Null);
    }

    [Test]
    public void TryParse_ReadsUserContentGivenAsAPlainString()
    {
        TranscriptLine line = Parse(TranscriptFixtures.CompactSummary);

        Assert.That(line.ToolResults, Is.Empty);
        Assert.That(line.Type, Is.EqualTo("user"));
    }

    [Test]
    public void TryParse_RecordsTheByteOffsetItWasGiven()
    {
        Assert.That(TranscriptLine.TryParse(TranscriptFixtures.UnknownType, 1234)!.ByteOffset, Is.EqualTo(1234));
    }

    private static TranscriptLine Parse(string text) =>
        TranscriptLine.TryParse(text) ?? throw new AssertionException("The fixture did not parse: " + text);
}
