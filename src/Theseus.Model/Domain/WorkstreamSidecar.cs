namespace Theseus.Model.Domain;

/// <summary>
/// One entry in <c>board.json</c>: everything about a workstream that the plan format has no room
/// for. Keyed to the plan file, so a plan can be hand-edited or hand-written without losing it.
/// </summary>
/// <param name="Key">The workstream's key, matching its plan file's basename.</param>
/// <param name="Column">The lane the card sits in, by name.</param>
/// <param name="IsBlocked">Whether the work is blocked.</param>
/// <param name="IsArchived">Whether the workstream is retired.</param>
/// <param name="ColorIsManual">Whether the colour was chosen by hand.</param>
/// <param name="ReopenTomorrow">Whether the morning ritual should start it.</param>
/// <param name="JiraKeys">Every Jira issue the workstream touches.</param>
/// <param name="StatusDocumentPath">The handover document.</param>
/// <param name="LastSessionId">The session the next launch resumes.</param>
/// <param name="CreatedUtc">When the sidecar was first written.</param>
/// <param name="UpdatedUtc">When the sidecar last changed.</param>
public sealed record WorkstreamSidecar(
    string Key,
    string Column,
    bool IsBlocked,
    bool IsArchived,
    bool ColorIsManual,
    bool ReopenTomorrow,
    IReadOnlyList<string> JiraKeys,
    string? StatusDocumentPath,
    string? LastSessionId,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc)
{
    /// <summary>
    /// The keys taken off this card by hand. Kept so that removing one means something lasting: the
    /// prompt and the session both go on naming keys every time the board is read, and without a
    /// record of what was dismissed there would be no way to be rid of one.
    /// </summary>
    public IReadOnlyList<string> RemovedJiraKeys { get; init; } = [];

    /// <summary>
    /// Whether the work is paused: set aside on purpose, keeping its stage. A flag like blocked, and
    /// no longer a column, because a paused card in a Paused column had lost where
    /// it was up to.
    /// </summary>
    public bool IsPaused { get; init; }

    /// <summary>
    /// The card whose session paused it, through pause_workstream, or null when the owner paused it or it is not paused
    /// (1.1e AC 14): a project's Start does not start it while this stands.
    /// </summary>
    public string? PausedBy { get; init; }

    /// <summary>Why that session paused it, or null.</summary>
    public string? PauseReason { get; init; }

    /// <summary>When this pause began, or null when it is not paused or was paused before the time was kept.</summary>
    public DateTimeOffset? PausedUtc { get; init; }

    /// <summary>The row of the board this card sits in: the kind of work, not how far along it is.</summary>
    public string? Area { get; init; }

    /// <summary>The terminal window this workstream's sessions start in, if not the one its area implies.</summary>
    public string? WindowGroup { get; init; }

    /// <summary>
    /// What this workstream's sessions are told on every start. Kept here and not in the plan file,
    /// because sessions rewrite their plan files and would drop a field they do not know about.
    /// </summary>
    public string? EveryStartPrompt { get; init; }

    /// <summary>
    /// What the card's sessions are for. Kept here, as the every-start prompt is, because sessions rewrite their plan
    /// files; and because only the board may set it (verifier-card AC 1 and 3).
    /// </summary>
    public WorkstreamRole Role { get; init; }

    /// <summary>For a Review or Tests card, the building card whose step it checks.</summary>
    public string? ChecksFor { get; init; }

    /// <summary>
    /// The owner's tags on the card (card-search-and-tags item 9), lower case. Kept here, per machine, and never in a
    /// plan file or a repo: sessions rewrite plan files, and tags are the owner's alone.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>The card's own run mode, tab or headless; null to take its project's default, then its role's.</summary>
    public RunMode? RunMode { get; init; }

    /// <summary>The circuit breaker that tripped on this card, kept until the owner resets it; null when none has.</summary>
    public BreakerTrip? Breaker { get; init; }

    /// <summary>When the owner last reset the card's breaker: its breakers count only the runs since.</summary>
    public DateTimeOffset? BreakerResetUtc { get; init; }

    /// <summary>The card's place in its cell, first is 1; null on an entry written before the board kept it.</summary>
    public int? Order { get; init; }
}
