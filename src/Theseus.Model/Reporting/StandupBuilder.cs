using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;

namespace Theseus.Model.Reporting;

/// <summary>
/// Builds the morning standup from records alone (1.10, criteria 4 to 18). A card's movement is shown once, under the item
/// it belongs to: the issue start_work named for its span; else the card's only work item; else the card's key its title
/// names; else the card is listed on no work item. A pull request is inside a Jira item when its card has one key or the
/// pull request's title begins with one; otherwise it is an item of its own.
/// </summary>
public sealed class StandupBuilder
{
    private const string UntrackedPrefix = "\u0000";

    private static readonly string[] Roles = ["Fix", "Verify", "Research", "Reproduce", "Spec", "Plan", "Build", "Review", "Lessons"];

    /// <summary>The report for the records' span.</summary>
    public StandupReport Build(StandupRecords records)
    {
        ArgumentNullException.ThrowIfNull(records);

        StandupWords words = new StandupWords(records.Span, records.Zone);
        StandupCardMovements movements = new StandupCardMovements(records, words);
        HashSet<string> known = records.Projects.Select(project => project.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Dictionary<(string? Project, string Label), Gathered> items = new Dictionary<(string? Project, string Label), Gathered>();
        Dictionary<string, string> labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (StandupCard card in records.Cards)
        {
            string? project = card.Project is { } named && known.Contains(named) ? named : null;
            List<string> keys = Keys(records, card);
            List<WorkItem> pullRequests = records.WorkItems.Where(item => Same(item.Workstream, card.Key) && item.Kind == WorkItemKind.PullRequest).ToList();
            Dictionary<string, string?> folded = pullRequests.ToDictionary(pr => pr.Id, pr => Fold(pr, keys), StringComparer.OrdinalIgnoreCase);
            List<string> ofCard = keys.Concat(pullRequests.Where(pr => folded[pr.Id] is null).Select(pr => Pr(pr.Id))).ToList();
            string? chosen = ofCard.Count == 1 ? ofCard[0] : TitleKey(card, keys) ?? movements.LatestIssue(card);

            List<StandupMovement> timed = movements.Of(card);
            List<StandupMovement> untimed = new List<StandupMovement>();

            foreach (WorkItem? pr in pullRequests)
            {
                StandupLine line = PullRequestLine(records, words, card, pr);
                StandupMovement movement = new StandupMovement(In(records, pr.RecordedUtc) ? pr.RecordedUtc : null, line, folded[pr.Id] ?? Pr(pr.Id));
                (movement.At is null ? untimed : timed).Add(movement);
            }

            if (timed.Count == 0)
            {
                continue;
            }

            string untracked = UntrackedPrefix + card.Key;
            Dictionary<string, List<StandupMovement>> groups = timed
                .Select(movement => (movement, target: movement.Target ?? movements.IssueAt(card, movement.At!.Value) ?? chosen ?? untracked))
                .GroupBy(pair => pair.target, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Select(pair => pair.movement).ToList(), StringComparer.OrdinalIgnoreCase);

            foreach (StandupMovement? movement in untimed.Where(movement => groups.ContainsKey(movement.Target!)))
            {
                groups[movement.Target!].Add(movement);
            }

            if (groups.TryGetValue(untracked, out List<StandupMovement>? loose) && ofCard.Count > 1)
            {
                loose.Add(new StandupMovement(null, new StandupLine($"Carries {StandupWords.List(ofCard)}.", "work-items.json and the card's Jira keys")));
            }

            string home = chosen is not null && groups.ContainsKey(chosen)
                ? chosen
                : groups.MaxBy(group => group.Value.Max(movement => movement.At ?? DateTimeOffset.MinValue)).Key;
            labels[card.Key] = home.StartsWith(UntrackedPrefix, StringComparison.Ordinal) ? card.Title : home;

            foreach ((string? target, List<StandupMovement>? moved) in groups)
            {
                if (!items.TryGetValue((project, target), out Gathered? item))
                {
                    item = new Gathered(target.StartsWith(UntrackedPrefix, StringComparison.Ordinal)
                        ? new StandupHeading(card.Title, null, null, $"board: card {card.Key}")
                        : Heading(records, card, target));
                    items[(project, target)] = item;
                }

                item.Parts.Add(new GatheredPart(card,
                    [.. moved.OrderBy(movement => movement.At ?? DateTimeOffset.MaxValue).Select(movement => movement.Line).DistinctBy(line => line.Text)],
                    moved.Max(movement => movement.At ?? DateTimeOffset.MinValue),
                    string.Equals(target, home, StringComparison.OrdinalIgnoreCase),
                    string.Equals(target, home, StringComparison.OrdinalIgnoreCase) ? Status(records, words, card) : null));
            }
        }

        List<StandupProject> projects = [];

        // Every project has its summary line (criterion 18); one with no movement lists nothing else.
        foreach (StandupProjectFacts facts in records.Projects)
        {
            StandupProject project = Project(items, facts.Name, facts.Title) ?? new StandupProject(facts.Name, facts.Title, [], [], []);
            projects.Add(project with { Summary = [Summary(records, facts, labels)] });
        }

        if (Project(items, null, StandupProject.NoProjectTitle) is { } noProject)
        {
            projects.Add(noProject);
        }

        return new StandupReport(records.Span, records.Zone, projects, Notices(records, words));
    }

    private static StandupProject? Project(Dictionary<(string? Project, string Label), Gathered> items, string? name, string title)
    {
        List<KeyValuePair<(string? Project, string Label), Gathered>> mine = items.Where(pair => string.Equals(pair.Key.Project, name, StringComparison.OrdinalIgnoreCase)).ToList();

        if (mine.Count == 0)
        {
            return null;
        }

        StandupItem Item(Gathered gathered)
        {
            bool several = gathered.Parts.Count > 1;
            List<StandupPart> parts = gathered.Parts.Select(part => new StandupPart(part.Card.Key, several ? RoleOf(part.Card.Title) : null, part.Lines)).ToList();
            List<GatheredPart> statuses = gathered.Parts.Where(part => part.Status is not null).ToList();
            StandupLine? now = statuses.Count switch
            {
                0 => null,
                1 when !several => new StandupLine($"Now: {statuses[0].Status}.", StatusSource),
                _ => new StandupLine($"Now: {string.Join(" ", statuses.Select(part => $"{RoleOf(part.Card.Title)} {part.Status}."))}", StatusSource),
            };
            List<StandupLine> objectives = gathered.Parts.Where(part => part.IsHome && part.Card.Objective is not null)
                .Select(part => part.Card.Objective!).DistinctBy(objective => objective.Number)
                .Select(objective => new StandupLine(
                    $"Objective {objective.Number}, {objective.Title}: {(objective.IsMet ? "met, " : string.Empty)}{objective.Ticked} of {objective.Total} criteria.",
                    $"project.md: objective {objective.Number}"))
                .ToList();

            return new StandupItem(gathered.Heading, now, objectives, parts, gathered.Parts.Max(part => part.Latest));
        }

        return new StandupProject(name, title,
            [.. mine.Where(pair => !pair.Key.Label.StartsWith(UntrackedPrefix, StringComparison.Ordinal)).Select(pair => Item(pair.Value)).OrderBy(item => item.Latest)],
            [.. mine.Where(pair => pair.Key.Label.StartsWith(UntrackedPrefix, StringComparison.Ordinal)).Select(pair => Item(pair.Value)).OrderBy(item => item.Latest)],
            []);
    }

    private const string StatusSource = "board: each card's stage and state; links.json: its latest report and confirmation; questions waiting";

    private static string? Status(StandupRecords records, StandupWords words, StandupCard card)
    {
        List<string> said = [];

        if (card.Question is { } question)
        {
            said.Add($"waits for your answer: {question.TrimEnd('.', '?')}?");
        }

        Link? latest = records.Links.Where(link => Same(link.From, card.Key) && link.LatestReport is not null && link.RemovedUtc is null)
            .MaxBy(link => link.LatestReport!.AtUtc);
        LinkReport? report = latest?.LatestReport;
        bool waiting = report is not null && (latest!.SatisfiedUtc is null || latest.SatisfiedUtc < report.AtUtc);

        if (waiting)
        {
            said.Add($"reported {report!.Verdict ?? "back"} {words.At(report.AtUtc)} and waits for your confirmation");
        }

        if (card.Stage is not null || card.State is not null)
        {
            said.Add(card.Stage is null ? card.State! : card.State is null ? $"at {card.Stage}" : $"at {card.Stage}, {card.State}");
        }

        if (report is not null && !waiting)
        {
            said.Add($"reported {report.Verdict ?? "back"} {words.At(report.AtUtc)}, and you confirmed it {words.At(latest!.SatisfiedUtc!.Value)}");
        }

        return said.Count == 0 ? null : string.Join("; ", said);
    }

    private static StandupLine Summary(StandupRecords records, StandupProjectFacts facts, Dictionary<string, string> labels)
    {
        List<PieceEvent> ticks = records.PieceEvents
            .Where(each => each.Kind == PieceEventKind.CriterionTicked && Same(each.Project, facts.Name) && In(records, each.At))
            .ToList();
        List<StandupObjective> met = facts.Objectives.Where(objective => objective.IsMet).ToList();
        List<string> metInSpan = met.Where(objective => ticks.Any(tick => tick.Objective == objective.Number)).Select(objective => objective.Number).ToList();
        int ticked = facts.Objectives.Sum(objective => objective.Ticked);
        int total = facts.Objectives.Sum(objective => objective.Total);
        int tickedInSpan = ticks.Select(tick => (tick.Objective, tick.Criterion)).Distinct().Count();

        string text = $"{facts.Title}: {met.Count} of {facts.Objectives.Count} objectives met"
                   + (metInSpan.Count > 0 ? $", {StandupWords.List(metInSpan)} in this span" : string.Empty)
                   + $". {ticked} of {total} criteria ticked"
                   + (tickedInSpan > 0 ? $", {tickedInSpan} of them in this span" : string.Empty) + ".";

        if (ticked == 0 && tickedInSpan == 0)
        {
            List<string> done = DoneInSpan(records, facts.Name).Select(card => labels.GetValueOrDefault(card.Key, card.Title)).Distinct().ToList();
            text += done.Count == 0
                ? " It records progress as stages, not ticks: no piece reported done in this span."
                : $" It records progress as stages, not ticks: {StandupWords.Count(done.Count, "piece", "pieces")} reported done in this span, {StandupWords.List(done)}.";
        }

        return new StandupLine(text, $"project.md of {facts.Name} now; piece-events.jsonl ticks; reports in the span");
    }

    private static IEnumerable<StandupCard> DoneInSpan(StandupRecords records, string project) =>
        records.Cards.Where(card => Same(card.Project, project)
                                    && (records.PieceEvents.Any(each => each.Kind == PieceEventKind.Reported && Same(each.By, card.Key)
                                                                        && In(records, each.At) && ReportVerdicts.ConfirmsInOnePress(each.Verdict))
                                        || records.Links.Any(link => Same(link.From, card.Key) && link.LatestReport is { } report
                                                                     && In(records, report.AtUtc) && ReportVerdicts.ConfirmsInOnePress(report.Verdict))));

    private static readonly PieceEventKind[] LaterKinds =
    [
        PieceEventKind.Decision, PieceEventKind.Round, PieceEventKind.Waiting, PieceEventKind.ObjectiveAdded, PieceEventKind.CriteriaSet,
        PieceEventKind.Reported, PieceEventKind.StandupNote,
    ];

    // The journal began with stages and ticks; decisions, rounds, waits and every report were added later, so each part says
    // from when it is kept when that falls inside the span.
    private static List<StandupLine> Notices(StandupRecords records, StandupWords words)
    {
        List<StandupLine> notices = [];
        DateTimeOffset? first = records.PieceEvents.Where(each => !LaterKinds.Contains(each.Kind)).Select(each => (DateTimeOffset?)each.At).Min();
        DateTimeOffset? later = records.PieceEvents.Where(each => LaterKinds.Contains(each.Kind)).Select(each => (DateTimeOffset?)each.At).Min();

        if (first is null || first > records.Span.From)
        {
            notices.Add(new StandupLine(first is null
                    ? "Stages and ticks are not recorded yet, so none are shown."
                    : $"Stages and ticks are recorded from {words.Day(first.Value)} at {words.Time(first.Value)}; earlier ones are not shown.",
                "piece-events.jsonl: its first stage or tick"));
        }

        if (later is null || later > records.Span.From)
        {
            notices.Add(new StandupLine(later is null
                    ? "Decisions, rounds, waits and earlier reports are not recorded yet, so none are shown."
                    : $"Decisions, rounds, waits and earlier reports are recorded from {words.Day(later.Value)} at {words.Time(later.Value)}; earlier ones are not shown.",
                "piece-events.jsonl: its first decision, round, wait, report or note"));
        }

        return notices;
    }

    private static List<string> Keys(StandupRecords records, StandupCard card) =>
        [.. card.JiraKeys.Concat(records.WorkItems.Where(item => Same(item.Workstream, card.Key) && item.Kind == WorkItemKind.Jira).Select(item => item.Id))
            .Select(key => key.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static string? Fold(WorkItem pr, List<string> keys) =>
        keys.Count == 1 ? keys[0] : keys.FirstOrDefault(key => pr.Title?.TrimStart().StartsWith(key, StringComparison.OrdinalIgnoreCase) == true);

    private static string? TitleKey(StandupCard card, List<string> keys)
    {
        List<string> named = JiraKeyExtractor.Extract(card.Title).Where(key => keys.Contains(key, StringComparer.OrdinalIgnoreCase)).Distinct().ToList();

        return named.Count == 1 ? named[0] : null;
    }

    private static StandupHeading Heading(StandupRecords records, StandupCard card, string label)
    {
        if (label.StartsWith("PR ", StringComparison.Ordinal))
        {
            string id = label[3..];
            WorkItem? pr = records.WorkItems.Where(item => item.Kind == WorkItemKind.PullRequest && item.Id == id)
                .OrderByDescending(item => Same(item.Workstream, card.Key)).FirstOrDefault();

            return new StandupHeading(label, pr?.Title ?? NoTitle, pr?.Url, $"work-items.json: {label}");
        }

        WorkItem? issue = records.WorkItems.Where(item => item.Kind == WorkItemKind.Jira && Same(item.Id, label))
            .OrderByDescending(item => Same(item.Workstream, card.Key)).FirstOrDefault();

        return new StandupHeading(label, issue?.Title ?? NoTitle, issue?.Url ?? JiraSite.IssueUrl(records.JiraSite, label),
            issue is null ? $"board: the Jira keys of {card.Key}" : $"work-items.json: {label}");
    }

    private const string NoTitle = "(no title recorded)";

    private static StandupLine PullRequestLine(StandupRecords records, StandupWords words, StandupCard card, WorkItem pr)
    {
        string recorded = In(records, pr.RecordedUtc) ? $", recorded {words.At(pr.RecordedUtc)}" : string.Empty;
        string where = pr.Url is null ? string.Empty : $": {pr.Url}";
        string state = card.PullRequestStates.TryGetValue(pr.Id, out string? shown)
            ? $"Now {StandupWords.Sentence(shown)}"
            : pr.Url is null
                ? "Its state is not read: no link is recorded for it."
                : !pr.Url.Contains("github.com", StringComparison.OrdinalIgnoreCase)
                ? "Its state is not read: Theseus reads only GitHub."
                : card.GitHubNeedsToken
                    ? "Its state is not read: GitHub shows this repository only with a token."
                    : "Its state is not read: the card has no answer from GitHub for it yet.";

        return new StandupLine($"PR {pr.Id}, {pr.Title ?? NoTitle}{recorded}{where}. {state}",
            $"work-items.json: PR {pr.Id}; its state as the card shows it", pr.Url);
    }

    private static string RoleOf(string title)
    {
        string first = title.Split(' ', 2)[0].TrimEnd(':');
        int open = title.LastIndexOf('(');
        string qualifier = open >= 0 && title.EndsWith(')') ? $" {title[open..]}" : string.Empty;

        return Roles.Contains(first, StringComparer.OrdinalIgnoreCase) ? $"{first}{qualifier}" : title;
    }

    private static string Pr(string id) => $"PR {id}";

    private static bool In(StandupRecords records, DateTimeOffset at) => at >= records.Span.From && at < records.Span.To;

    private static bool Same(string? one, string? other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

    private sealed class Gathered(StandupHeading heading)
    {
        public StandupHeading Heading { get; } = heading;

        public List<GatheredPart> Parts { get; } = [];
    }

    private sealed record GatheredPart(StandupCard Card, IReadOnlyList<StandupLine> Lines, DateTimeOffset Latest, bool IsHome, string? Status);
}
