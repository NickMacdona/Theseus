using Theseus.Core.Mailbox;

namespace Theseus.Core.Proposals;

/// <summary>
/// The limits on a proposal and every text this feature puts in front of a session or the owner. Each
/// states facts and, where there is one, a path; none says what to do about them.
/// </summary>
public static class ProposalText
{
    public const string ApprovedKind = "proposals.approved";

    public const string RejectedKind = "proposals.rejected";

    public const string ReportKind = "proposals.report";

    public const string LogProposed = "proposal.proposed";

    public const string LogUpdated = "proposal.updated";

    public const string LogWithdrawn = "proposal.withdrawn";

    public const string LogApproved = "proposal.approved";

    public const string LogRejected = "proposal.rejected";

    public const string LogMade = "proposal.made-from";

    public const string LogReportSent = "proposal.report-sent";

    public const string LogReportReceived = "proposal.report-received";

    public const string LogProblem = "proposal.problem";

    /// <summary>The folder under the proposing card's data folder that holds reports too long for a message.</summary>
    public const string PointerFolder = "proposals";

    public const int MaxTitleLength = 80;

    public const int MaxOpeningLength = 2000;

    public const long MaxBriefBytes = 256 * 1024;

    public const int MaxCriteria = 12;

    public const int MaxCriterionLength = 200;

    public const int MaxReportBackLength = 300;

    public const int MaxNoteLength = 300;

    public const int MaxReportLength = 2000;

    public const int MaxWaiting = 3;

    /// <summary>The deepest a card made from a proposal can be and still propose.</summary>
    public const int MaxProposerDepth = 1;

    /// <summary>Rejected and withdrawn proposals kept per card. Waiting and approved ones are always kept.</summary>
    public const int ClosedKept = 20;

    public static IReadOnlyList<MessageKindInfo> Kinds { get; } =
    [
        new(ApprovedKind, MessageUrgency.Normal, DeliverMidTurn: true),
        new(RejectedKind, MessageUrgency.Normal, DeliverMidTurn: true),
        new(ReportKind, MessageUrgency.Normal, DeliverMidTurn: true),
    ];

    public static string Describe(ProposalState state) => state switch
    {
        ProposalState.Waiting => "waiting",
        ProposalState.Approved => "approved",
        ProposalState.Rejected => "rejected",
        ProposalState.Withdrawn => "withdrawn",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Not a proposal state."),
    };

    public static string Describe(ProposalKind kind) => kind == ProposalKind.Fork ? "fork" : "fresh";

    public static string Approved(Proposal proposal, string madeTitle, string madeKey) =>
        $"Proposal {proposal.Id} (\"{proposal.Title}\") was approved: it is now card \"{madeTitle}\" ({madeKey}).";

    public static string Rejected(Proposal proposal, string? note) => string.IsNullOrWhiteSpace(note)
        ? $"Proposal {proposal.Id} (\"{proposal.Title}\") was rejected."
        : $"Proposal {proposal.Id} (\"{proposal.Title}\") was rejected. Note: {note}";

    public static string ReportHeader(string reporterTitle, string reporterKey, string proposalId) =>
        $"Report from card \"{reporterTitle}\" ({reporterKey}) on proposal {proposalId}";

    public static string Report(string reporterTitle, string reporterKey, string proposalId, string text, string? file) =>
        file is null
            ? $"{ReportHeader(reporterTitle, reporterKey, proposalId)}: {text}"
            : $"{ReportHeader(reporterTitle, reporterKey, proposalId)}: {text}\nFile: {file}";

    public static string ReportInFile(string reporterTitle, string reporterKey, string proposalId, int length) =>
        $"{ReportHeader(reporterTitle, reporterKey, proposalId)}: {length} characters, in the file named below.";

    public static string NotWaiting(Proposal proposal) =>
        $"Proposal {proposal.Id} is already {Describe(proposal.State)}.";

    public static string NoSuch(string id, string cardKey) => $"There is no proposal {id} on card {cardKey}.";
}
