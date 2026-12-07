using Theseus.Model.Projects;
using Theseus.Model.Proposals;

namespace Theseus.App.ViewModels;

public sealed partial class ShellViewModel
{
    /// <summary>
    /// Opens the one proposal window (sessions-run-the-project 0.2), from the banner, the Links pane, the project view or
    /// the proposals list: Approve makes the card, Reject… records the note and tells the proposer, Cancel decides nothing.
    /// </summary>
    public void ReviewProposal(Theseus.Model.Proposals.WorkstreamProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        if (Board.Card(proposal.RequesterKey) is not { } parent)
        {
            Warn($"{proposal.RequesterKey}, which proposed {proposal.Request.Title}, is no longer on the board.");

            return;
        }

        if (!proposal.IsPending)
        {
            Warn($"{proposal.Request.Title} is already {proposal.Status.ToString().ToLowerInvariant()}.");

            return;
        }

        ShowProposalWindow?.Invoke(new ProposalWindowViewModel(proposal, parent.Title, ReadBrief(proposal.Request.Brief),
            WhyNotApproveNow,
            each => Approve(each, startNow: false).Refusal,
            (each, note) => Chains?.Proposals?.Reject(each.Id, note) ?? "Theseus is not taking proposals."));
    }

    /// <summary>Opens the proposal window for a proposal by its id (a "Waits for you" line, 0.2).</summary>
    public void ReviewProposal(string proposalId)
    {
        if (Chains?.Proposals?.Find(proposalId) is { } proposal)
        {
            ReviewProposal(proposal);
        }
        else
        {
            Warn($"There is no proposal {proposalId}.");
        }
    }

    /// <summary>Shows a proposal's window; set by the app.</summary>
    public Action<ProposalWindowViewModel>? ShowProposalWindow { get; set; }

    /// <summary>
    /// Creates the card for a proposal its session approved when the owner told it to, as Approve in the proposal window does
    /// (0.3), whether or not the composer is open: nothing typed there is touched.
    /// </summary>
    public Theseus.Model.Proposals.ProposalApproval ApproveFromSession(Theseus.Model.Proposals.WorkstreamProposal proposal, bool startNow)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        return Approve(proposal, startNow);
    }

    /// <summary>
    /// Makes the card a project's session proposed, without the owner's approval (sessions-run-the-project item 1): the
    /// same checks and card as an approval, kept in its history as created by that session, and nobody told.
    /// </summary>
    public Theseus.Model.Proposals.ProposalApproval CreateForSession(Theseus.Model.Proposals.WorkstreamProposal proposal, bool startNow)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        if (Board.Card(proposal.RequesterKey) is not { Workstream.Project: { } project })
        {
            return Theseus.Model.Proposals.ProposalApproval.Refused($"{proposal.RequesterKey} is not in a project, so its proposals wait for the user.");
        }

        ProposalApproval made = Approve(proposal, startNow, bySession: true);

        // The card is made before its row is written, so a row that could not be written leaves it ad hoc: say so.
        return made.Key is { } key && !string.Equals(Board.Card(key)?.Workstream.Project, project, StringComparison.OrdinalIgnoreCase)
            ? made with { Shortfall = string.IsNullOrWhiteSpace(Notice) ? $"its row was not written, so it is not in {project}" : Notice }
            : made;
    }

    private Theseus.Model.Proposals.ProposalApproval Approve(Theseus.Model.Proposals.WorkstreamProposal proposal, bool startNow,
        bool bySession = false)
    {
        // The window is not modal and a session may approve or withdraw meanwhile, so the book is asked again here, on the
        // board's thread, rather than trusting the proposal as it was when the window opened.
        if (Chains?.Proposals?.Find(proposal.Id) is not { IsPending: true } current)
        {
            return Theseus.Model.Proposals.ProposalApproval.Refused(Chains?.Proposals?.Find(proposal.Id) is { } decided
                ? $"{proposal.Request.Title} is already {decided.Status.ToString().ToLowerInvariant()}."
                : $"There is no proposal {proposal.Id}.");
        }

        proposal = current;

        if (Board.Card(proposal.RequesterKey) is not { } parent)
        {
            return Theseus.Model.Proposals.ProposalApproval.Refused($"{proposal.RequesterKey} is no longer on the board.");
        }

        if (WhyCannotApprove(proposal) is { } cannot)
        {
            return Theseus.Model.Proposals.ProposalApproval.Refused($"It cannot be approved yet: {cannot}");
        }

        return NewWorkstream.CreateFromProposal(parent.Workstream, proposal, startNow, bySession);
    }

    private string? WhyNotApproveNow(Theseus.Model.Proposals.WorkstreamProposal proposal) =>
        Board.Card(proposal.RequesterKey) is not { } parent
            ? $"{proposal.RequesterKey} is no longer on the board"
            : !System.IO.Directory.Exists(parent.Workstream.WorkingDirectory)
                ? $"{parent.Workstream.WorkingDirectory}, {parent.Title}'s working directory, is not there"
                : WhyCannotApprove(proposal);

    private static string? ReadBrief(string path)
    {
        try
        {
            return System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : null;
        }
        catch (System.IO.IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Why a proposal cannot be approved yet, or null (1.1e AC 31): one from a card in a project must name an objective of
    /// its file, and the file must read.
    /// </summary>
    private string? WhyCannotApprove(Theseus.Model.Proposals.WorkstreamProposal proposal) =>
        Board.Card(proposal.RequesterKey) is not { Workstream.Project: { } project }
            ? null
            : Readable(project) is { File: { } file } reading
                ? Theseus.Model.Proposals.ProposalRow.WhyNot(file, proposal.Request)
                  ?? (_stores.Projects.IsCurrent(reading) ? null : $"{project}'s project.md changed since Theseus read it; wait a moment and try again.")
                : $"{project}'s project.md does not read, so its row cannot be written. Update it first.";

    /// <summary>A proposal the owner rejected on the board: its proposer is told, with his note (1.1e AC 27a).</summary>
    public void ProposalRejected(Theseus.Model.Proposals.WorkstreamProposal proposal, string? note)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        Tell(Board.Card(proposal.RequesterKey), OwnerEvents.Rejected(proposal.Request.Title, note));
    }
}
