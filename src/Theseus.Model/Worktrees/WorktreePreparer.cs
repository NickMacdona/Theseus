using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.Model.Repos;

namespace Theseus.Model.Worktrees;

/// <summary>
/// Has a card's repos ready before its session opens (worktree-per-repo, objective 2.1): a worktree per repo at
/// <c>&lt;worktrees&gt;\&lt;slug&gt;\&lt;repo&gt;</c>, all on the row's branch, with each clone found by the layout rule.
/// Every repo is checked before any worktree is made, so a refusal found by checking leaves nothing half made (AC 9).
/// It never clones, fetches, checks out, pushes or deletes a branch (AC 7, 11).
/// </summary>
public sealed class WorktreePreparer
{
    private readonly IGit _git;
    private readonly IGitRemoteReader? _remotes;

    /// <summary>Creates a preparer over a git runner.</summary>
    public WorktreePreparer(IGit git, IGitRemoteReader? remotes = null)
    {
        _git = git ?? throw new ArgumentNullException(nameof(git));
        _remotes = remotes;
    }

    /// <summary>Checks and makes what the card's row asks for, or says why it must not start.</summary>
    public WorktreePreparation Prepare(WorktreeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!RowRepos.MakesWorktrees(request.Branch)
            || string.IsNullOrWhiteSpace(request.ClonesFolder)
            || string.IsNullOrWhiteSpace(request.WorktreesFolder)
            || string.IsNullOrWhiteSpace(request.Slug))
        {
            return WorktreePreparation.Nothing;
        }

        IReadOnlyList<RowRepo> repos = RowRepos.For(request.ReposCell, request.ProjectText, request.ProjectName);

        if (repos.Count == 0)
        {
            return WorktreePreparation.Nothing;
        }

        string branch = request.Branch!.Trim();
        CloneLocator locator = new CloneLocator(request.ClonesFolder, _remotes);
        List<Step> steps = new List<Step>();

        foreach (RowRepo repo in repos)
        {
            (string? refusal, Step? step) = Check(repo, branch, locator, request);

            if (refusal is not null)
            {
                return WorktreePreparation.Refused(refusal);
            }

            steps.Add(step!);
        }

        if (steps.Where(step => step.Kind != WorktreeKind.InPlace).GroupBy(step => step.Folder, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1) is { } clash)
        {
            return WorktreePreparation.Refused(
                $"Two repos would share the worktree {clash.Key}: {string.Join(" and ", clash.Select(step => step.ClonePath))}.");
        }

        List<PreparedRepo> ready = new List<PreparedRepo>();

        foreach (Step step in steps)
        {
            if (step.Add is { } arguments)
            {
                GitResult added = _git.Run(step.ClonePath, arguments);

                if (!added.Succeeded)
                {
                    TheseusLog.Warning("git worktree add for {Folder} failed: {Error}", step.Folder, added.Error);

                    return WorktreePreparation.Refused(
                        $"The worktree {step.Folder} could not be made: {added.FirstErrorLine}"
                        + (added.TimedOut
                            ? $" It may be half made: check it, and remove it with git worktree remove --force {step.Folder} if it is, before starting again."
                            : string.Empty)
                        + (ready.Any(each => each.Kind == WorktreeKind.Made) ? " The worktrees already made stay, and are taken as they are next time." : string.Empty),
                        ready);
                }

                TheseusLog.Information("Made the worktree {Folder} of {ClonePath} on {Branch}", step.Folder, step.ClonePath, branch);
            }

            ready.Add(new PreparedRepo(step.Repo, step.ClonePath, step.Folder,
                step.Kind == WorktreeKind.InPlace ? GitBranchReader.Read(step.ClonePath) : branch, step.Kind));
        }

        return new WorktreePreparation(ready, branch, null);
    }

    private (string? Refusal, Step? Step) Check(RowRepo repo, string branch, CloneLocator locator, WorktreeRequest request)
    {
        CloneMatch match = locator.Find(repo.Reference);

        if (match.ClonePath is not { } clone)
        {
            return (match.Candidates.Count == 0
                ? $"No clone of {repo.Entry} was found in {locator.ClonesFolder}. Theseus does not clone: clone it there, or correct the row's Repos."
                : $"{repo.Entry} matches {match.Candidates.Count} clones, so Theseus cannot tell which to use: {string.Join(", ", match.Candidates)}. Write the row's repo in full, as <host>/<owner>/<repo>.", null);
        }

        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(clone));

        if (repo.IsWorkedInPlace)
        {
            return (null, new Step(name, clone, clone, WorktreeKind.InPlace, null));
        }

        string folder = ListedWorktree.Normal(Path.Combine(request.WorktreesFolder!, request.Slug, name));
        GitResult listing = _git.Run(clone, "worktree", "list", "--porcelain");

        if (!listing.Succeeded)
        {
            return ($"The worktrees of {clone} could not be listed: {listing.FirstErrorLine}", null);
        }

        IReadOnlyList<ListedWorktree> listed = ListedWorktree.Parse(listing.Output);

        if (listed.FirstOrDefault(each => each.Is(folder)) is { } there)
        {
            return string.Equals(there.Branch, branch, StringComparison.Ordinal)
                ? (null, new Step(name, clone, folder, WorktreeKind.Adopted, null))
                : ($"{folder} is on {there.Branch ?? "a detached head"}, not {branch}. Put it on {branch}, or correct the row's Branch.", null);
        }

        // The branch already checked out elsewhere is the card's code, wherever it was put: a worktree made by hand before
        // Theseus made them, or one card sharing its primary branch's worktree. Refusing it would stop every such card.
        if (listed.FirstOrDefault(each => string.Equals(each.Branch, branch, StringComparison.Ordinal)) is { } elsewhere)
        {
            // The first entry is the clone itself, which stays on its trunk, pull only; it is never handed over as a worktree.
            return elsewhere.Is(clone)
                ? ($"{branch} is checked out in the clone {clone} itself. Put the clone back on its trunk so a worktree can have the branch, or mark the repo worked in place in the Repos table.", null)
                : (null, new Step(name, clone, elsewhere.Folder, WorktreeKind.Adopted, null));
        }

        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
        {
            return (GitRepository.IsRoot(folder)
                ? $"{folder} is already a repository, but not a worktree of {clone}."
                : $"{folder} is not empty and is not a worktree. Move what is in it, then start again.", null);
        }

        if (Exists(clone, $"refs/heads/{branch}"))
        {
            return (null, new Step(name, clone, folder, WorktreeKind.Made, ["worktree", "add", folder, branch]));
        }

        if (Exists(clone, $"refs/remotes/origin/{branch}"))
        {
            return (null, new Step(name, clone, folder, WorktreeKind.Made, ["worktree", "add", "--track", "-b", branch, folder, $"origin/{branch}"]));
        }

        return Base(clone, request.PrimaryBranch) is { } start
            ? (null, new Step(name, clone, folder, WorktreeKind.Made, ["worktree", "add", "--no-track", "-b", branch, folder, start]))
            : ($"{clone} has neither the primary branch {request.PrimaryBranch} nor a trunk (origin/HEAD, main or master) to branch {branch} from.", null);
    }

    /// <summary>
    /// What a new branch is made from (AC 10): the project's primary branch where the clone has it, otherwise the clone's
    /// trunk. A project whose primary branch carries no code, as Bug Fixing's does, so branches off each repo's trunk.
    /// </summary>
    private string? Base(string clone, string? primary)
    {
        if (ProjectBranchRules.HasPrimary(primary))
        {
            string name = primary!.Trim();

            if (Exists(clone, $"refs/remotes/origin/{name}"))
            {
                return $"refs/remotes/origin/{name}";
            }

            if (Exists(clone, $"refs/heads/{name}"))
            {
                return $"refs/heads/{name}";
            }
        }

        GitResult head = _git.Run(clone, "symbolic-ref", "--quiet", "refs/remotes/origin/HEAD");

        if (head.Succeeded && head.Output.Trim() is { Length: > 0 } trunk)
        {
            return trunk;
        }

        return new[] { "refs/remotes/origin/main", "refs/remotes/origin/master", "refs/heads/main", "refs/heads/master" }
            .FirstOrDefault(reference => Exists(clone, reference));
    }

    private bool Exists(string clone, string reference) =>
        _git.Run(clone, "rev-parse", "--verify", "--quiet", $"{reference}^{{commit}}").Succeeded;

    private sealed record Step(string Repo, string ClonePath, string Folder, WorktreeKind Kind, string[]? Add);
}
