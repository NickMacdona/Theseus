using Theseus.Model.Attention;
using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.Model.Reporting.Time;
using Theseus.Model.Running;

namespace Theseus.Tests.Reporting.Time;

/// <summary>Small boards, lines and runs for the Time window's tests, read from nowhere on this machine.</summary>
public static class TimeFixtures
{
    /// <summary>Saturday 28 November 2026, the day the tests look at.</summary>
    public static readonly DateOnly Day = new(2026, 11, 28);

    /// <summary>A moment on <see cref="Day"/>, UTC.</summary>
    public static DateTimeOffset At(int hour, int minute = 0) => new(2026, 11, 28, hour, minute, 0, TimeSpan.Zero);

    /// <summary>A card.</summary>
    public static Workstream Card(string key, string title, string? project = null, string? area = "Dev") =>
        new(key, title, "#336699", ColorIsManual: false, @"C:\work", [], "prompt", 1, "In progress",
            IsBlocked: false, ReopenTomorrow: false, IsArchived: false, LastSessionId: null, [], StatusDocumentPath: null, DateTimeOffset.UnixEpoch)
        {
            Area = area,
            Project = project,
        };

    /// <summary>Two cards in one project and one ad hoc.</summary>
    public static IReadOnlyList<Workstream> BoardCards() =>
    [
        Card("cache", "Cache spike", "atlas"),
        Card("auth", "Auth research", "atlas"),
        Card("tidy", "Tidy up", area: "Admin"),
    ];

    /// <summary>A machine line stamped the 7.3 way, UTC offset.</summary>
    public static AttentionInterval Machine(string card, DateTimeOffset start, DateTimeOffset end, string? session = "s1", string? project = "atlas") =>
        new(AttentionKind.Machine, card, start, end) { Session = session, Project = project, Offset = "+00:00" };

    /// <summary>An attended line stamped the 7.3 way, UTC offset.</summary>
    public static AttentionInterval Attended(string card, DateTimeOffset start, DateTimeOffset end, string? project = "atlas") =>
        new(AttentionKind.Attended, card, start, end) { Project = project, Offset = "+00:00", Source = "theseus" };

    /// <summary>A start mark.</summary>
    public static WorkMark Start(string card, string issue, DateTimeOffset at, string session = "s1") =>
        new(session, card, WorkMarkKind.Start, issue, null, at);

    /// <summary>A stop mark.</summary>
    public static WorkMark Stop(string card, DateTimeOffset at, string session = "s1") =>
        new(session, card, WorkMarkKind.Stop, null, null, at);

    /// <summary>Facts over the board, no membership, read in UTC.</summary>
    public static IReadOnlyList<TimeFact> Facts(
        IReadOnlyList<AttentionInterval> intervals, IReadOnlyList<WorkMark>? marks = null, IReadOnlyList<LockWait>? waits = null) =>
        TimeFactBuilder.Build(intervals, marks ?? [], waits ?? [], BoardCards(), _ => null, TimeZoneInfo.Utc, At(23));

    /// <summary>A ledger run.</summary>
    public static RunFact Run(string card, string title, DateTimeOffset start, DateTimeOffset end, decimal? cost, long tokens = 1000, string? project = "atlas") =>
        new(Guid.NewGuid(), card, title, project, start, end, DateOnly.FromDateTime(start.UtcDateTime), cost, tokens, nameof(RunOutcome.Completed)) { Area = "Dev" };

    /// <summary>The 7.3 method break, recorded long enough ago that attended time is trusted on <see cref="Day"/>.</summary>
    public static IReadOnlyList<MethodBreak> TrustedBreak() =>
        [new MethodBreak(MethodBreaks.AllTimeRecorded, new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero), "test")];

    /// <summary>A query for <see cref="Day"/>.</summary>
    public static TimeQuery Today(IReadOnlyList<TimeDimension> groupBy, IReadOnlyList<TimeMeasure>? measures = null, AttentionKind? kind = null) =>
        new(new TimeFilter(TimeRange.For(TimeRangeKind.Today, Day), Kind: kind), groupBy, measures ?? TimeMeasures.All);

    /// <summary>Data with attended time trusted.</summary>
    public static TimeData Data(IReadOnlyList<TimeFact> facts, IReadOnlyList<RunFact>? runs = null, IReadOnlyList<OpenTime>? open = null) =>
        new(facts, runs ?? [], open ?? [], [], TrustedBreak());

    /// <summary>A membership lookup with one card in a project's work item.</summary>
    public static Func<string, ProjectMember?> Members(string card, string project, string slug, string pieceId) =>
        key => key == card ? new ProjectMember(project, slug) { PieceId = pieceId } : null;
}
