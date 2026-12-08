using Theseus.Model.Domain;

namespace Theseus.Model.Projects;

/// <summary>
/// A piece of work: one workstreams row of a project file, worked by one card, shown by its name with its stages (1.1d
/// AC 1). A card linked into the project that no project file lists is a piece of its own, with no objective (AC 13).
/// </summary>
/// <param name="Name">Its name: the row's records folder name, or the linked card's name.</param>
/// <param name="CardKey">The key of the card that works it, as the row's Workstream names it.</param>
/// <param name="Workstream">That card's name on screen.</param>
/// <param name="ObjectiveNumber">Its objective's number, or null when no project file lists it.</param>
/// <param name="ObjectiveTitle">Its objective's title, or null when no project file lists it.</param>
/// <param name="Pipeline">The pipeline it runs, or null when its objective has none chosen.</param>
/// <param name="RecordsFolder">The full path of its <c>work\&lt;piece&gt;\</c> folder, or null when there is none.</param>
/// <param name="IsBeforeKit">Whether the project file lists it as work from before method-v0.2.</param>
/// <param name="Stages">Its stages, in pipeline order.</param>
public sealed record PieceOfWork(
    string Name,
    string CardKey,
    string Workstream,
    string? ObjectiveNumber,
    string? ObjectiveTitle,
    PipelineKind? Pipeline,
    string? RecordsFolder,
    bool IsBeforeKit,
    IReadOnlyList<StageNode> Stages)
{
    /// <summary>Its card on the board, or null when none has its key.</summary>
    public PieceCard? Card { get; init; }

    /// <summary>Whether its card's current piece is this one (its last row), so the card's session and actions apply.</summary>
    public bool IsCurrentPiece { get; init; }

    /// <summary>The owner's latest acceptance of its spec, any version, for Properties (1.1e AC 29).</summary>
    public SpecAcceptance? Acceptance { get; init; }

    /// <summary>What its session reported the owner said in its tab, waiting for him to confirm (1.1e AC 28).</summary>
    public ReportedAcceptance? Reported { get; init; }

    /// <summary>Whether a project file lists it; false for a linked card listed nowhere (AC 13).</summary>
    public bool IsListed { get; init; } = true;

    /// <summary>Its kind, shown by its box's title bar (1.1f A1).</summary>
    public PieceKind Kind { get; init; } = PieceKind.Build;

    /// <summary>What its box is titled: what it achieves (1.1f A4).</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Its row's "Added &lt;date&gt;" or "Rework" tag, or null.</summary>
    public PlanTag? Tag { get; init; }

    /// <summary>The round it belongs to: its objective's, else its parent's, else the latest (1.1f C14).</summary>
    public int Round { get; init; } = 1;

    /// <summary>Its row's Branch, or null when no project file lists it.</summary>
    public string? Branch { get; init; }

    /// <summary>Its row's Repos, or null when no project file lists it.</summary>
    public string? Repos { get; init; }

    /// <summary>Whether project.md marks its objective Done and every one of its criteria is ticked.</summary>
    public bool IsObjectiveDone { get; init; }

    /// <summary>The title of the piece that handed it work, or null.</summary>
    public string? ParentTitle { get; init; }

    /// <summary>The card of the piece it sits under, by hand-over; null for a root.</summary>
    public string? ParentCardKey { get; init; }

    /// <summary>The titles of the pieces it handed work to, in file order (1.1f E26).</summary>
    public IReadOnlyList<string> HandedOnTo { get; init; } = [];

    /// <summary>Whether its card has reported back on the hand-over that gave it this work.</summary>
    public bool HasReportedBack { get; init; }

    /// <summary>Its passes of review and tests, from its records folder.</summary>
    public CheckHistory Checks { get; init; } = new([]);

    /// <summary>Its Review and Tests cards, beneath it; empty for a piece that is not its card's current one.</summary>
    public IReadOnlyList<PieceCard> CheckCards { get; init; } = [];

    /// <summary>
    /// Whether a pass is under way on a step that is finished: its report accepted, its objective done, or its card moved
    /// on to another piece. Such a pass is a leftover: it is not stalled, not running, and nothing starts it.
    /// </summary>
    public bool HasLeftoverChecks => Checks.IsUnderway && (!IsCurrentPiece || IsAccepted || IsObjectiveDone);

    /// <summary>
    /// What the owner holds its pass under way by, such as its card paused or its project stopped: the pass waits on him
    /// lifting it, so it is not stalled. Null when no pass is under way, the pass is a leftover, or nothing he chose holds it.
    /// </summary>
    public string? ChecksHeldBecause => Checks.IsUnderway && !HasLeftoverChecks ? Card?.ChecksHeld : null;

    /// <summary>
    /// Why its pass under way is not running, so it waits for the owner to start it again or clear it: a card that could
    /// not be made or started, or a half yet to report whose card is missing or neither running nor starting. Null when
    /// no pass is under way, the pass is a leftover or held by the owner, or each half still to report has its card at work.
    /// </summary>
    public string? ChecksStalledBecause
    {
        get
        {
            if (HasLeftoverChecks || ChecksHeldBecause is not null || Checks.Current is not { } pass)
            {
                return null;
            }

            if (pass.Stalled is { } recorded)
            {
                return recorded;
            }

            return (pass.Review is null ? IdleHalf(WorkstreamRole.Reviewer, "Review") : null)
                   ?? (pass.Tests is null ? IdleHalf(WorkstreamRole.Tester, "Tests") : null);
        }
    }

    private string? IdleHalf(WorkstreamRole role, string name) =>
        CheckCards.FirstOrDefault(card => card.Role == role && !card.IsArchived) is not { } card ? $"its {name} card was never made"
        : card.HasSession || card.IsStarting || card.IsHeadless || card.Lifecycle == SessionLifecycle.NeedsAttention ? null
        : $"{card.Title} is not running";

    /// <summary>Whether that report was confirmed by the owner on the board.</summary>
    public bool IsReportConfirmed { get; init; }

    /// <summary>
    /// A report its session filed after the owner confirmed an earlier one, or null: shown on its box with Open report,
    /// and counted nowhere, since the link is already satisfied.
    /// </summary>
    public Theseus.Model.Links.LinkReport? LaterReport { get; init; }

    /// <summary>The latest work another card of the project gave its card, on its current piece only; null otherwise.</summary>
    public HandIn? HandIn { get; init; }

    /// <summary>The link the later report came on, by id, so opening it can be remembered; null with none.</summary>
    public string? LaterReportLink { get; init; }

    /// <summary>What its card's session said it is doing, while it is working on this piece; null when it has not said.</summary>
    public SessionStageReport? NowAt { get; init; }

    /// <summary>Whether its spec (a bug's rule) is written and waits for the owner's acceptance.</summary>
    public bool AwaitsSpecAcceptance { get; init; }

    /// <summary>Whether a ticked criterion of its objective gives its report as evidence of acceptance.</summary>
    public bool IsAcceptedByEvidence { get; init; }

    /// <summary>Whether the user accepted its report, on its link or, for older cards, as a ticked criterion's evidence.</summary>
    public bool IsAccepted => IsReportConfirmed || IsAcceptedByEvidence;

    /// <summary>
    /// The card whose session is doing its current stage: while it is in its checks, a running Review or Tests card of
    /// the step; otherwise, or when none runs, its own card while its session works this piece. Null when no session is.
    /// </summary>
    public PieceCard? StageSession(bool inChecks)
    {
        PieceCard? own = IsCurrentPiece && Card is { HasSession: true } card ? card : null;

        return inChecks ? CheckCards.FirstOrDefault(check => check.HasSession) ?? own : own;
    }

    /// <summary>Whether it is freeform: its pipeline is freeform or not chosen yet, so it has the one Work stage.</summary>
    public bool IsFreeform => Pipeline is null or PipelineKind.Freeform;

    /// <summary>"feature", "bug" or "freeform", for its box.</summary>
    public string KindWord => Pipeline switch
    {
        PipelineKind.Feature => "feature",
        PipelineKind.Bug => "bug",
        _ => "freeform",
    };

    /// <summary>"objective 1.1", or "not in project.md" for a linked card listed nowhere.</summary>
    public string ObjectiveLabel => ObjectiveNumber is null ? "not in project.md" : $"objective {ObjectiveNumber}";

    private readonly PieceStatusOnce _status = new();

    /// <summary>Its status, worked out once from what it holds.</summary>
    public PieceStatus Status => _status.For(this);
}
