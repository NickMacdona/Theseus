using System.IO;
using Theseus.Model.Attention;
using Theseus.Model.Diagnostics;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Persistence;
using Theseus.Model.Projects;
using Theseus.Model.Reporting;
using Theseus.Model.Repos;
using Theseus.Model.Worktrees;

namespace Theseus.App.Services;

/// <summary>
/// Reads the records the morning standup is built from (1.10): the data folder's logs and books, each piece's work folder,
/// and each card's branch reflogs. Runs off the board's thread; reads only, and writes nothing anywhere (criterion 21).
/// </summary>
public sealed class StandupRecordsReader
{
    private static readonly string[] Trunks = ["main", "master", "develop", "trunk"];

    private readonly IGit _git;
    private readonly WorkItemBook? _workItems;
    private readonly LinkBook? _links;
    private readonly CardEventLog _cardEvents;
    private readonly OwnerEventLog _ownerEvents;
    private readonly WorkLog _work;
    private readonly Func<IReadOnlyList<PieceEvent>> _pieceEvents;

    /// <summary>Creates the reader over the books Theseus keeps.</summary>
    public StandupRecordsReader(IGit git, WorkItemBook? workItems, LinkBook? links, CardEventLog cardEvents, OwnerEventLog ownerEvents, WorkLog work,
        Func<IReadOnlyList<PieceEvent>> pieceEvents)
    {
        _git = git;
        _workItems = workItems;
        _links = links;
        _cardEvents = cardEvents;
        _ownerEvents = ownerEvents;
        _work = work;
        _pieceEvents = pieceEvents;
    }

    /// <summary>The standup for a day, as of now.</summary>
    public StandupReport Read(StandupSnapshot snapshot, DateOnly day, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        StandupDay span = StandupDay.For(day, now, zone);
        List<ProjectFileReading> readable = snapshot.Readings.Where(reading => reading.File is not null).ToList();
        StandupCard[] cards = new StandupCard[snapshot.Cards.Count];

        Parallel.For(0, snapshot.Cards.Count, index => cards[index] = Card(snapshot.Cards[index], snapshot, readable, span));

        StandupRecords records = new StandupRecords(span, zone, cards,
            [.. readable.Select(reading => new StandupProjectFacts(reading.Name, reading.File!.Title,
                [.. reading.File.Phases.SelectMany(phase => phase.Objectives).Select(Objective)]))])
        {
            WorkItems = [.. snapshot.Cards.SelectMany(card => _workItems?.For(card.Workstream.Key) ?? [])],
            Work = _work.Read(),
            CardEvents = _cardEvents.All(),
            OwnerEvents = _ownerEvents.All(),
            Links = _links?.All ?? [],
            PieceEvents = _pieceEvents(),
            JiraSite = snapshot.JiraSite,
        };

        StandupReport report = new StandupBuilder().Build(records);
        TheseusLog.Information("Built the standup for {Day}: {Projects} projects, {Items} items", day, report.Projects.Count,
            report.Projects.Sum(project => project.Items.Count + project.Untracked.Count));

        return report;
    }

    private StandupCard Card(StandupCardSource source, StandupSnapshot snapshot, List<ProjectFileReading> readings, StandupDay span)
    {
        Workstream card = source.Workstream;
        ProjectMember? member = snapshot.MemberOf(card.Key);
        ProjectFileReading? reading = member is null ? null : readings.FirstOrDefault(each => string.Equals(each.Name, member.Project, StringComparison.OrdinalIgnoreCase));
        ProjectObjective? objective = member is null ? null : reading?.File?.ObjectiveOf(member.Slug);
        string? workFolder = member is null || reading?.Folder is null ? null : Path.Combine(reading.Folder, "work", member.Slug);

        return new StandupCard(card.Key, card.Title, member?.Project, card.JiraKeys)
        {
            Slug = member?.Slug,
            Objective = objective is null ? null : Objective(objective),
            Stage = source.Stage,
            State = source.State,
            Question = source.Question,
            // Only GitHub's "does not show … without a token" (a private repo), not its rate limit for calls without one.
            GitHubNeedsToken = source.StatusRows.Any(row => row.Detail.Contains("does not show", StringComparison.OrdinalIgnoreCase)
                                                            && row.Detail.Contains("without a token", StringComparison.OrdinalIgnoreCase)),
            Artefacts = Artefacts(workFolder),
            Branches = Branches(source.Repos ?? CardRepos.Read(card.AddDirectories), workFolder, span),
            PullRequestStates = PullRequestStates(source),
        };
    }

    // Each pull request's row as the card shows it, with the newest CI run's row from the same repo when there is one.
    private static Dictionary<string, string> PullRequestStates(StandupCardSource source)
    {
        List<(string Text, string? Url, string Detail)> runs = source.StatusRows.Where(row => row.Url is { } url && url.Contains("/actions/runs/", StringComparison.Ordinal)).ToList();

        return source.StatusRows
            .Where(row => row.Url is { } url && url.Contains("/pull/", StringComparison.Ordinal))
            .GroupBy(row => row.Url![(row.Url!.LastIndexOf('/') + 1)..])
            .ToDictionary(group => group.Key, group =>
            {
                (string Text, string? Url, string Detail) pr = group.First();
                string repo = pr.Url![..pr.Url!.IndexOf("/pull/", StringComparison.Ordinal)];
                string? run = runs.Where(each => each.Url!.StartsWith(repo + "/", StringComparison.OrdinalIgnoreCase)).Select(each => each.Text).FirstOrDefault();

                return run is null || pr.Text.Contains(run, StringComparison.Ordinal) ? pr.Text : $"{pr.Text}; newest CI run: {run}";
            });
    }

    private static StandupObjective Objective(ProjectObjective objective) =>
        new(objective.Number, objective.Title, objective.TickedCount, objective.Criteria.Count);

    private static IReadOnlyList<(string Name, DateTimeOffset Created)> Artefacts(string? folder)
    {
        try
        {
            return folder is null || !Directory.Exists(folder)
                ? []
                : [.. Directory.EnumerateFiles(folder, "*.md").Select(file => (Path.GetFileName(file), new DateTimeOffset(File.GetCreationTimeUtc(file), TimeSpan.Zero)))];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private List<BranchMovement> Branches(IReadOnlyList<CardRepo> repos, string? workFolder, StandupDay span)
    {
        List<BranchMovement> moved = [];

        foreach (CardRepo? repo in repos.Where(repo => repo.Branch is { } branch && !branch.StartsWith("detached", StringComparison.Ordinal)))
        {
            if (Trunks.Contains(repo.Branch, StringComparer.OrdinalIgnoreCase))
            {
                // The trunk is everyone's: only the card's own folder counts, and only when the folder is in this repo.
                if (workFolder is not null && Directory.Exists(workFolder)
                    && Path.GetFullPath(workFolder).StartsWith(Path.GetFullPath(repo.Path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase))
                {
                    moved.Add(BranchMovement.OnTrunk(_git, workFolder, repo.Branch!, ".", span.From, span.To));
                }

                continue;
            }

            moved.Add(BranchMovement.Of(repo.Path, repo.Branch!, BranchReflog.Read(_git, repo.Path, repo.Branch!), span.From, span.To));
        }

        return moved;
    }
}
