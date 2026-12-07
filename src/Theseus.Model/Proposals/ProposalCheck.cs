using System.Text.RegularExpressions;
using Theseus.Model.Domain;
using Theseus.Model.Links;

namespace Theseus.Model.Proposals;

/// <summary>
/// What a proposed workstream must pass before it reaches the board, and what the owner is warned about
/// when it does. A refusal is for what would let a session reach past its own card: a brief that is a
/// handoff, a Jira key it does not hold, a chain more than two deep. Everything that is only worth a
/// look - a title like an existing card's, a brief that mentions a branch or a push - is a warning,
/// because the owner decides.
/// </summary>
public static partial class ProposalCheck
{
    /// <summary>How many hand-overs below a root a proposer may be. A child may propose; a grandchild may not.</summary>
    public const int MaximumProposerDepth = 1;

    /// <summary>The longest brief read for warnings. A brief is a page or two; past this it is not read at all.</summary>
    private const long LongestBriefRead = 256 * 1024;

    /// <summary>Checks a proposal from <paramref name="requesterKey"/> against the board as it stands.</summary>
    /// <param name="request">What was asked for.</param>
    /// <param name="requesterKey">The proposing workstream.</param>
    /// <param name="board">The board as of its last refresh.</param>
    /// <param name="links">Every link ever made, removed ones included, so removing a link cannot reset the depth.</param>
    /// <param name="paths">What a session may not name, or null to skip that rule.</param>
    /// <param name="briefFolderName">The board's brief folder, relative to the proposer's working directory.</param>
    /// <param name="project">The proposer's project, or null for a card on the ordinary board.</param>
    public static ProposalCheckResult Check(ProposalRequest request, string requesterKey, BoardSnapshot board,
        IReadOnlyList<Link> links, SessionPathRule? paths, string briefFolderName, ProposalProject? project = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(links);

        if (string.IsNullOrWhiteSpace(request.Title))
        {
            return ProposalCheckResult.Refused("title is required.");
        }

        if (string.IsNullOrWhiteSpace(request.DoneCriteria))
        {
            return ProposalCheckResult.Refused("done_criteria is required: what the new workstream must produce to be finished.");
        }

        if (request.Slug is { } slug && !Projects.ProjectMembership.IsSlug(slug))
        {
            return ProposalCheckResult.Refused(
                $"slug '{slug}' is not a workstream slug: lower-case letters, digits and hyphens, as in the project file's table.");
        }

        if (board.Card(requesterKey) is not { } requester)
        {
            return ProposalCheckResult.Refused($"{requesterKey} is not on the board, so it cannot propose a workstream.");
        }

        if (requester.Workstream.IsArchived)
        {
            return ProposalCheckResult.Refused($"{requester.Title} is archived, so it cannot propose a workstream.");
        }

        if (string.IsNullOrWhiteSpace(request.Brief) || !Path.IsPathFullyQualified(request.Brief.Trim()))
        {
            return ProposalCheckResult.Refused("brief must be the absolute path of a file you have already written.");
        }

        string brief = request.Brief.Trim();

        if (!File.Exists(brief))
        {
            return ProposalCheckResult.Refused($"{brief} does not exist. Write the brief first, then propose.");
        }

        foreach (string? path in new[] { brief, request.ExpectedOutput?.Trim() }.OfType<string>().Where(path => path.Length > 0))
        {
            if (paths?.Refusal(path, board) is { } refusal)
            {
                return ProposalCheckResult.Refused(refusal);
            }
        }

        if (request.ExpectedOutput is { } output && output.Trim().Length > 0 && !Path.IsPathFullyQualified(output.Trim()))
        {
            return ProposalCheckResult.Refused("expected_output must be an absolute path, or left out.");
        }

        HashSet<string> held = new HashSet<string>(requester.Workstream.JiraKeys, StringComparer.OrdinalIgnoreCase);

        if (request.JiraKeys.FirstOrDefault(key => !held.Contains(key.Trim())) is { } stranger)
        {
            return ProposalCheckResult.Refused(
                $"{stranger} is not on {requester.Title}'s card. A new workstream can carry only issues its parent already holds.");
        }

        if (Depth(requesterKey, links) > MaximumProposerDepth)
        {
            return ProposalCheckResult.Refused(
                $"{requester.Title} is already two hand-overs below where its chain started, so it cannot propose another. "
                + "Tell the user what you would have proposed; they can make it on the board.");
        }

        return new ProposalCheckResult(null, Warnings(request, brief, requester, board, briefFolderName, project));
    }

    /// <summary>How many hand-overs lead down to this card, counting removed links and archived ancestors.</summary>
    public static int Depth(string key, IReadOnlyList<Link> links)
    {
        ArgumentNullException.ThrowIfNull(links);

        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { key };
        int depth = 0;
        string current = key;

        while (links.Where(link => link.Kind == LinkKind.HandsOver && Same(link.To, current))
                   .OrderBy(link => link.IsActive ? 0 : 1)
                   .FirstOrDefault() is { } parent
               && seen.Add(parent.From))
        {
            depth++;
            current = parent.From;
        }

        return depth;
    }

    private static List<string> Warnings(ProposalRequest request, string brief, BoardSnapshotCard requester,
        BoardSnapshot board, string briefFolderName, ProposalProject? project)
    {
        List<string> warnings = new List<string>();
        string title = request.Title.Trim();
        string key = WorkstreamKey.FromTitle(title);

        foreach (BoardSnapshotCard? card in board.Cards.Where(card => !card.Workstream.IsArchived))
        {
            if (string.Equals(card.Title.Trim(), title, StringComparison.OrdinalIgnoreCase) || Same(card.Key, key))
            {
                warnings.Add($"Looks like the existing card {card.Title} ({card.Key}).");
            }
            else if (card.Workstream.Prompt.Contains(brief, StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add($"{card.Title} ({card.Key}) already starts from this brief.");
            }
        }

        string folder = Path.GetFullPath(Path.Combine(requester.Workstream.WorkingDirectory,
            string.IsNullOrWhiteSpace(briefFolderName) ? BriefFolder.DefaultName : briefFolderName.Trim()));

        string? records = project is null ? null : Path.GetFullPath(project.RecordsFolder);

        foreach (string? path in new[] { brief, request.ExpectedOutput?.Trim() }.OfType<string>().Where(path => path.Length > 0))
        {
            if (Inside(path, folder) || (records is not null && Inside(path, records)))
            {
                continue;
            }

            warnings.Add(records is null
                ? $"{path} is outside the brief folder, {folder}."
                : $"{path} is outside the project's records folder, {records}, and the brief folder, {folder}.");
        }

        string text = $"{BriefText(brief)}\n{request.DoneCriteria}";

        if (Branch().IsMatch(text))
        {
            if (project?.GrantedPrimary is not { } primary)
            {
                warnings.Add("The brief or done criteria mention a branch or worktree. Nothing in an approval authorises that.");
            }
            else if (OtherBranches(text, primary, request) is { Count: > 0 } others)
            {
                warnings.Add($"The brief or done criteria name {string.Join(", ", others)}, which is neither the project's "
                             + $"primary branch, {primary}, nor the new card's own. The project's branch rules do not cover that.");
            }
        }

        foreach ((Regex? pattern, string? what) in Flags)
        {
            if (pattern.IsMatch(text))
            {
                warnings.Add($"The brief or done criteria mention {what}. Nothing in an approval authorises that.");
            }
        }

        return warnings;
    }

    /// <summary>
    /// The branches the text names that the project's grant does not cover: a trunk, or a branch under the primary's owner
    /// other than the primary, the new card's <c>&lt;owner&gt;/&lt;slug&gt;</c> and the branch its row names. A text that only
    /// says "branch" or "worktree" names none: the card's own branch is the one its row and the grant give it (1.4c).
    /// </summary>
    private static List<string> OtherBranches(string text, string primary, ProposalRequest request)
    {
        string owner = primary.LastIndexOf('/') is var slash and > 0 ? primary[..(slash + 1)] : string.Empty;
        HashSet<string> allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { primary };

        if (request.Slug is { } slug)
        {
            allowed.Add(owner + slug);
        }

        if (request.Branch is { } branch)
        {
            allowed.Add(branch.Trim());
        }

        List<string> named = Trunk().Matches(text).Select(match => match.Groups["trunk"].Value.ToLowerInvariant()).ToList();

        if (owner.Length > 0)
        {
            named.AddRange(Regex.Matches(text, $@"(?<![\w./-]){Regex.Escape(owner)}[A-Za-z0-9._/-]*[A-Za-z0-9_]",
                RegexOptions.IgnoreCase).Select(match => match.Value));
        }

        return [.. named.Where(name => !allowed.Contains(name)).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private static bool Inside(string path, string folder) =>
        Path.GetFullPath(path).StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static readonly (Regex Pattern, string What)[] Flags =
    [
        (JiraCreation(), "raising a Jira item"),
        (Push(), "a push"),
        (PullRequest(), "a pull request"),
    ];

    private static string BriefText(string brief)
    {
        try
        {
            return new FileInfo(brief).Length <= LongestBriefRead ? File.ReadAllText(brief) : string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\b(branch|branches|worktree|worktrees)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Branch();

    [GeneratedRegex(@"`(?<trunk>main|master|trunk)`|\b(into|off|onto|from|against)\s+(the\s+)?(?<trunk>main|master|trunk)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex Trunk();

    [GeneratedRegex(@"\b(raise|create|open|file)\s+(a\s+|an\s+|new\s+)*(jira|ticket|issue|story|bug|epic|task)\b", RegexOptions.IgnoreCase)]
    private static partial Regex JiraCreation();

    [GeneratedRegex(@"\b(git\s+push|push\s+(it|this|the|to)|force-push)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Push();

    [GeneratedRegex(@"\b((?i:pull\s+requests?)|PRs?)\b")]
    private static partial Regex PullRequest();
}
