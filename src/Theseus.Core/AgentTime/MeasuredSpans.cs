namespace Theseus.Core.AgentTime;

/// <summary>A stretch of time, both ends in UTC.</summary>
public readonly record struct UtcSpan(DateTimeOffset Start, DateTimeOffset End)
{
    public double Seconds => (End - Start).TotalSeconds;
}

/// <summary>
/// What one transcript has been measured as so far: closed stretches, the stretch still open, and
/// how far into the file the measuring has got. A line at or before <see cref="Offset"/> has been
/// applied already and is skipped, which is what makes a line delivered twice count once.
/// </summary>
public sealed class MeasuredSpans
{
    /// <summary>The byte offset of the last line applied, or -1 before the first.</summary>
    public long Offset { get; set; } = -1;

    public List<UtcSpan> Closed { get; set; } = [];

    public DateTimeOffset? OpenStart { get; set; }

    public DateTimeOffset? OpenLast { get; set; }

    /// <summary>
    /// Every silence between two consecutive lines of a stretch that was longer than the limit on
    /// the clock. None of it is counted; whether it was sleep is decided against the sleep log when
    /// the time is read.
    /// </summary>
    public List<UtcSpan> Silences { get; set; } = [];

    /// <summary>
    /// The index in <see cref="Closed"/> from which stretches were closed without a turn's own
    /// duration. A later duration that covers them replaces them.
    /// </summary>
    public int ProvisionalFrom { get; set; }

    public DateTimeOffset? FirstUtc { get; set; }

    public DateTimeOffset? LastUtc { get; set; }

    /// <summary>True when the line is new; it is then recorded as applied.</summary>
    public bool Take(long byteOffset)
    {
        if (byteOffset <= Offset)
        {
            return false;
        }

        Offset = byteOffset;

        return true;
    }

    /// <summary>Closes whatever is open and opens a new stretch here.</summary>
    public void Open(DateTimeOffset at)
    {
        Close();
        OpenStart = at;
        OpenLast = at;
        Seen(at);
    }

    /// <summary>
    /// Extends the open stretch to here, or opens one when none is open. After a silence longer
    /// than <paramref name="silenceLimit"/> the stretch ends at the line before it and a new one
    /// starts here.
    /// </summary>
    public void Extend(DateTimeOffset at, TimeSpan silenceLimit)
    {
        if (OpenStart is not { } start || OpenLast is not { } last)
        {
            Open(at);

            return;
        }

        if (at <= last)
        {
            return;
        }

        Seen(at);

        if (at - last > silenceLimit)
        {
            if (last > start)
            {
                Closed.Add(new UtcSpan(start, last));
            }

            Silences.Add(new UtcSpan(last, at));
            OpenStart = at;
        }

        OpenLast = at;
    }

    public void ExtendIfOpen(DateTimeOffset at, TimeSpan silenceLimit)
    {
        if (OpenStart is not null)
        {
            Extend(at, silenceLimit);
        }
    }

    public void Close()
    {
        if (OpenStart is { } start && OpenLast is { } last && last > start)
        {
            Closed.Add(new UtcSpan(start, last));
        }

        OpenStart = null;
        OpenLast = null;
    }

    /// <summary>
    /// Ends a turn whose own duration is known. The stretch from <paramref name="start"/> to
    /// <paramref name="end"/> replaces what the turn's line timestamps had built, unless a silence
    /// over the limit fell inside it: then the stretches either side of the silence stand, because
    /// the duration includes the silence.
    /// </summary>
    public void CloseWithDuration(DateTimeOffset start, DateTimeOffset end, TimeSpan silenceLimit)
    {
        if (Silences.Count > 0 && Silences[^1].End >= start)
        {
            ExtendIfOpen(end, silenceLimit);
            Close();
            ProvisionalFrom = Closed.Count;

            return;
        }

        if (OpenLast is { } last && end - last > silenceLimit)
        {
            Extend(end, silenceLimit);
            Close();
            ProvisionalFrom = Closed.Count;

            return;
        }

        OpenStart = null;
        OpenLast = null;

        while (Closed.Count > ProvisionalFrom && Closed[^1].Start >= start)
        {
            Closed.RemoveAt(Closed.Count - 1);
        }

        if (Closed.Count > ProvisionalFrom && Closed[^1].End > start)
        {
            Closed[^1] = Closed[^1] with { End = start };
        }

        if (end > start)
        {
            Closed.Add(new UtcSpan(start, end));
        }

        ProvisionalFrom = Closed.Count;
        Seen(start);
        Seen(end);
    }

    /// <summary>Every stretch, the open one ending at its last line or at <paramref name="openUntil"/> when that is later.</summary>
    public IReadOnlyList<UtcSpan> All(DateTimeOffset? openUntil = null)
    {
        List<UtcSpan> spans = [.. Closed];

        if (OpenStart is { } start && OpenLast is { } last)
        {
            DateTimeOffset end = openUntil is { } until && until > last ? until : last;

            if (end > start)
            {
                spans.Add(new UtcSpan(start, end));
            }
        }

        return spans;
    }

    private void Seen(DateTimeOffset at)
    {
        if (FirstUtc is null || at < FirstUtc)
        {
            FirstUtc = at;
        }

        if (LastUtc is null || at > LastUtc)
        {
            LastUtc = at;
        }
    }
}

public sealed class SubAgentMeasurement
{
    public string AgentId { get; set; } = string.Empty;

    public string? AgentType { get; set; }

    public string? Description { get; set; }

    /// <summary>The folder under the session's sub-agents folder, empty for a direct sub-agent; a workflow agent's names its workflow.</summary>
    public string Group { get; set; } = string.Empty;

    public bool Finished { get; set; }

    /// <summary>Null while the sub-agent has only read.</summary>
    public CountedReason? Reason { get; set; }

    public MeasuredSpans Spans { get; set; } = new();
}

public sealed class SessionMeasurement
{
    public string SessionId { get; set; } = string.Empty;

    /// <summary>Lines stamped before this are history a forked session inherited, counted on the card they were written for.</summary>
    public DateTimeOffset? CountFromUtc { get; set; }

    /// <summary>The whole transcript was measured after the session stopped being the card's current one.</summary>
    public bool Complete { get; set; }

    public MeasuredSpans Spans { get; set; } = new();

    public Dictionary<string, SubAgentMeasurement> SubAgents { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>A card's measured agent time, as kept in its <c>time-measured</c> section.</summary>
public sealed class CardMeasurement
{
    public const int CurrentSchemaVersion = 2;

    /// <summary>Zero when read from a file that predates the version, which is refused like any other version.</summary>
    public int SchemaVersion { get; set; }

    public Dictionary<string, SessionMeasurement> Sessions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
