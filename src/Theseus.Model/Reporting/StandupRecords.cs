using Theseus.Model.Attention;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;

namespace Theseus.Model.Reporting;

/// <summary>Everything the standup reads, as plain data: the records Theseus keeps and the cards' facts now.</summary>
/// <param name="Span">The span of time.</param>
/// <param name="Zone">The zone times are written in.</param>
/// <param name="Cards">The board's cards, in board order.</param>
/// <param name="Projects">The projects, in board order.</param>
public sealed record StandupRecords(StandupDay Span, TimeZoneInfo Zone, IReadOnlyList<StandupCard> Cards, IReadOnlyList<StandupProjectFacts> Projects)
{
    /// <summary>The work items recorded against cards.</summary>
    public IReadOnlyList<WorkItem> WorkItems { get; init; } = [];

    /// <summary>start_work and stop_work.</summary>
    public IReadOnlyList<WorkMark> Work { get; init; } = [];

    /// <summary>The cards' lifecycle events.</summary>
    public IReadOnlyList<CardEvent> CardEvents { get; init; } = [];

    /// <summary>What the owner did that concerns each card.</summary>
    public IReadOnlyList<OwnerEvent> OwnerEvents { get; init; } = [];

    /// <summary>The links between cards, with their latest report and its confirmation.</summary>
    public IReadOnlyList<Link> Links { get; init; } = [];

    /// <summary>piece-events.jsonl.</summary>
    public IReadOnlyList<PieceEvent> PieceEvents { get; init; } = [];

    /// <summary>The Jira site's base URL, for a key with no URL recorded, or null.</summary>
    public string? JiraSite { get; init; }
}
