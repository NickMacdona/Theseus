using Theseus.Core.Transcripts;

namespace Theseus.Core.AgentTime;

public enum TimeLineKind
{
    Ignored,

    /// <summary>Something the user typed: it starts a turn, ending whichever was open.</summary>
    Prompt,

    /// <summary>The session at work: it extends the open turn, or starts one when none is open.</summary>
    Activity,

    /// <summary>Extends an open turn but never starts one: a compaction summary, or text injected for the session.</summary>
    Continue,

    TurnEnd,
}

/// <summary>The little of a transcript line that measuring time needs, so a line's text is not kept.</summary>
public readonly record struct TimeLine(
    long ByteOffset, TimeLineKind Kind, DateTimeOffset? AtUtc, long? DurationMs, CountedReason? Reason)
{
    private const string MetaMarker = "\"isMeta\":true";

    public static TimeLine OfSession(TranscriptLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (line.Type == "system" && line.Subtype == TranscriptLine.TurnDurationSubtype)
        {
            return new TimeLine(line.ByteOffset, TimeLineKind.TurnEnd, line.TimestampUtc, line.TurnDurationMs, null);
        }

        if (line.TimestampUtc is null || line.IsSidechain)
        {
            return new TimeLine(line.ByteOffset, TimeLineKind.Ignored, null, null, null);
        }

        TimeLineKind kind = line.Type switch
        {
            "assistant" => TimeLineKind.Activity,
            "user" when line.ToolResults.Count > 0 => TimeLineKind.Activity,
            "user" when line.IsCompactSummary || line.Text.Contains(MetaMarker, StringComparison.Ordinal) => TimeLineKind.Continue,
            "user" => TimeLineKind.Prompt,
            _ => TimeLineKind.Ignored,
        };

        return new TimeLine(line.ByteOffset, kind, line.TimestampUtc, null, null);
    }

    public static TimeLine OfSubAgent(TranscriptLine line, AgentTimeRules rules)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(rules);

        CountedReason? reason = null;

        foreach (ToolCall call in line.ToolCalls)
        {
            reason = rules.Qualifies(call, line.TimestampUtc);

            if (reason is not null)
            {
                break;
            }
        }

        return new TimeLine(line.ByteOffset, line.TimestampUtc is null ? TimeLineKind.Ignored : TimeLineKind.Activity,
            line.TimestampUtc, null, reason);
    }
}

/// <summary>Applies lines to what a transcript has been measured as. A line already applied changes nothing.</summary>
public static class TranscriptMeasurer
{
    public static bool Apply(SessionMeasurement session, TimeLine line, TimeSpan silenceLimit)
    {
        ArgumentNullException.ThrowIfNull(session);

        MeasuredSpans spans = session.Spans;

        if (!spans.Take(line.ByteOffset))
        {
            return false;
        }

        bool Inherited(DateTimeOffset at) => session.CountFromUtc is { } from && at < from;

        switch (line.Kind)
        {
            case TimeLineKind.Prompt when line.AtUtc is { } at && !Inherited(at):
                spans.Open(at);
                break;

            case TimeLineKind.Activity when line.AtUtc is { } at && !Inherited(at):
                spans.Extend(at, silenceLimit);
                break;

            case TimeLineKind.Continue when line.AtUtc is { } at && !Inherited(at):
                spans.ExtendIfOpen(at, silenceLimit);
                break;

            case TimeLineKind.TurnEnd when (line.AtUtc ?? spans.OpenLast) is { } end && !Inherited(end):
                if (line.DurationMs is { } duration and >= 0)
                {
                    DateTimeOffset start = end - TimeSpan.FromMilliseconds(duration);

                    if (session.CountFromUtc is { } from && start < from)
                    {
                        start = from;
                    }

                    spans.CloseWithDuration(start, end, silenceLimit);
                }
                else
                {
                    spans.ExtendIfOpen(end, silenceLimit);
                    spans.Close();
                    spans.ProvisionalFrom = spans.Closed.Count;
                }

                break;
        }

        return true;
    }

    public static bool Apply(SubAgentMeasurement agent, TimeLine line, TimeSpan silenceLimit)
    {
        ArgumentNullException.ThrowIfNull(agent);

        if (!agent.Spans.Take(line.ByteOffset))
        {
            return false;
        }

        agent.Reason ??= line.Reason;

        if (line.AtUtc is { } at)
        {
            agent.Spans.Extend(at, silenceLimit);
        }

        return true;
    }
}
