using System.Text.Json.Serialization;

namespace Theseus.Core.Proposals;

public enum ProposalKind
{
    /// <summary>The new card's session starts as a fork of the proposer's session, with its conversation.</summary>
    Fork,

    /// <summary>The new card's session starts with no history.</summary>
    Fresh,
}

public enum ProposalState
{
    Waiting,

    Approved,

    Rejected,

    Withdrawn,
}

/// <summary>What a card made from a proposal sent back. The latest one is kept.</summary>
/// <param name="File">The path of a longer document the reporting session named, or null.</param>
public sealed record ProposalReport(string Text, string? File, DateTimeOffset AtUtc, string FromSessionId);

/// <summary>One proposal for a new card, kept on the card that proposed it.</summary>
/// <param name="CardKey">The proposing card.</param>
/// <param name="Opening">The words the new card's session opens with, as the proposer wrote them.</param>
/// <param name="Brief">The full path of the file describing the work.</param>
/// <param name="WaitForIt">Whether the proposer asked to be linked as blocked by the new card.</param>
/// <param name="ReportBack">What the proposer wants to hear when the work is done.</param>
/// <param name="OwnerNote">The owner's note on a rejection.</param>
/// <param name="MadeCardKey">The card an approved proposal became.</param>
/// <param name="StartProblem">Why the made card was not started, or what else went wrong after it was made.</param>
public sealed record Proposal(
    string Id,
    string CardKey,
    string SessionId,
    string Title,
    string Opening,
    string Brief,
    IReadOnlyList<string> DoneCriteria,
    ProposalKind Kind,
    string? Issue,
    bool WaitForIt,
    string? ReportBack,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc,
    ProposalState State,
    DateTimeOffset? DecidedUtc = null,
    string? OwnerNote = null,
    string? MadeCardKey = null,
    string? MadeCardTitle = null,
    string? StartProblem = null,
    ProposalReport? Report = null)
{
    [JsonIgnore]
    public bool IsWaiting => State == ProposalState.Waiting;

    public static string NewId() => "P" + Guid.NewGuid().ToString("N")[..8];
}

/// <summary>Where a card made from a proposal came from, written once on that card when it is made.</summary>
/// <param name="Depth">1 for a card a plain card proposed, 2 for a card proposed by a depth-1 card.</param>
public sealed record ProposalOrigin(
    string ProposerKey,
    string ProposerTitle,
    string ProposalId,
    int Depth,
    ProposalKind Kind,
    string Brief,
    IReadOnlyList<string> DoneCriteria,
    string? ReportBack,
    DateTimeOffset MadeUtc);

/// <summary>Everything this feature keeps for one card: what it proposed and, if it was itself proposed, by whom.</summary>
public sealed record CardProposals
{
    public const string Section = "proposals";

    public const int CurrentSchemaVersion = 1;

    public static CardProposals None { get; } = new();

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public IReadOnlyList<Proposal> Proposals { get; init; } = [];

    public ProposalOrigin? Origin { get; init; }
}

/// <summary>What a session asks to be proposed, as it sent it.</summary>
public sealed record ProposalRequest(
    string CardKey,
    string SessionId,
    string? Title,
    string? Opening,
    string? Brief,
    IReadOnlyList<string>? DoneCriteria,
    string? Kind,
    string? Issue,
    bool WaitForIt,
    string? ReportBack);

/// <param name="Updated">A waiting proposal of the same title was changed in place of a new one being made.</param>
public sealed record ProposalOutcome(Proposal? Proposal, bool Updated, string? Refusal)
{
    public static ProposalOutcome Refused(string refusal) => new(null, false, refusal);
}

/// <summary>What the owner settled before approving. Null keeps what the proposal says.</summary>
/// <param name="Stage">The lane the card goes in; null for the proposer's own.</param>
/// <param name="Area">The area the card goes in; null for the proposer's own.</param>
public sealed record ApprovalChoices(
    string? Title = null,
    ProposalKind? Kind = null,
    string? Stage = null,
    string? Area = null,
    bool StartNow = true,
    bool? WaitForIt = null);

/// <summary>What approving came to.</summary>
/// <param name="Proposal">The proposal as it now stands; null when nothing changed.</param>
/// <param name="Refusal">Why the proposal is still waiting, or was not waiting to begin with.</param>
/// <param name="Problems">What went wrong after the card was made. The proposal is approved all the same.</param>
public sealed record ApprovalOutcome(Proposal? Proposal, string? Refusal, IReadOnlyList<string> Problems)
{
    public bool Approved => Proposal is { State: ProposalState.Approved };

    public static ApprovalOutcome Refused(string refusal) => new(null, refusal, []);
}

/// <summary>A report as recorded, or why it was not.</summary>
public sealed record ReportOutcome(Proposal? Proposal, string? MessageId, string? Refusal);
