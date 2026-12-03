using Theseus.Model.CiStatus;
using Theseus.Model.Domain;
using Theseus.Model.Repos;

namespace Theseus.App.ViewModels;

/// <summary>What one card's repositories say, as read off the window's thread: the repos, the pull requests the card names, its branch line and the repos its status covers.</summary>
/// <param name="Repos">The card's repos.</param>
/// <param name="PullRequests">The pull requests the card names, with where each lives.</param>
/// <param name="Branch">The card's branch line.</param>
/// <param name="StatusRepos">The repos its build status covers.</param>
public sealed record CardRepoReading(
    IReadOnlyList<CardRepo> Repos,
    IReadOnlyList<PullRequestLink> PullRequests,
    BranchLine Branch,
    IReadOnlyList<CardStatusRepo> StatusRepos)
{
    /// <summary>Reads a card's repos once, for its pull requests, its branch line and, unless archived, its status repos.</summary>
    public CardRepoReading(Workstream workstream, bool isArchived, PullRequestResolver pullRequests,
        Func<string?, IReadOnlyList<CardRepo>, IReadOnlyList<CardStatusRepo>> statusRepos)
        : this(CardRepos.Read(workstream.AddDirectories), workstream, isArchived, pullRequests, statusRepos)
    {
    }

    /// <summary>Shows what was read on the card.</summary>
    public void ShowOn(WorkstreamCardViewModel card)
    {
        card.Repos = Repos;
        card.PullRequests = PullRequests;
        card.Branch = Branch.Text;
        card.BranchTooltip = Branch.Tooltip;
        card.BranchesDiffer = Branch.Differs;
        card.StatusRepos = StatusRepos;
    }

    private CardRepoReading(IReadOnlyList<CardRepo> repos, Workstream workstream, bool isArchived, PullRequestResolver pullRequests,
        Func<string?, IReadOnlyList<CardRepo>, IReadOnlyList<CardStatusRepo>> statusRepos)
        : this(repos, pullRequests.Resolve(workstream, [.. repos.Select(repo => repo.Path)]), BranchLines.For(workstream.WorkingDirectory, repos),
            isArchived ? [] : statusRepos(workstream.WorkingDirectory, repos))
    {
    }
}
