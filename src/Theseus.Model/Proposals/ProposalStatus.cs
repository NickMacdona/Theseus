namespace Theseus.Model.Proposals;

/// <summary>Where a proposed workstream stands. Only the owner moves one out of pending, except its own proposer withdrawing it.</summary>
public enum ProposalStatus
{
    /// <summary>Waiting for the owner on the board.</summary>
    Pending,

    /// <summary>The owner created the card it asked for.</summary>
    Approved,

    /// <summary>The owner turned it down.</summary>
    Rejected,

    /// <summary>The proposing workstream took it back before the owner decided.</summary>
    Withdrawn,
}
