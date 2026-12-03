using System.Text.RegularExpressions;
using Theseus.Model.Attention;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;

namespace Theseus.Model.Reporting;

/// <summary>
/// Everything one card did in the standup's span, as lines with times (1.10, criterion 13), each from one record. Which item
/// each line goes under is <see cref="StandupBuilder"/>'s; this only says what the records say.
/// </summary>
internal sealed partial class StandupCardMovements(StandupRecords records, StandupWords words)
{
    private readonly DateTimeOffset _from = records.Span.From;
    private readonly DateTimeOffset _to = records.Span.To;

    /// <summary>The card's timed movements in the span.</summary>
    public List<StandupMovement> Of(StandupCard card)
    {
        List<StandupMovement> moved = [];
        moved.AddRange(Worked(card));
        moved.AddRange(CardEvents(card));
        moved.AddRange(OwnerEvents(card));
        moved.AddRange(Reports(card));
        moved.AddRange(Journal(card));
        moved.AddRange(Artefacts(card));
        moved.AddRange(Branches(card));
        moved.AddRange(JiraRecorded(card));

        return moved;
    }

    /// <summary>The issue start_work named for the moment, or null when none was being worked on.</summary>
    public string? IssueAt(StandupCard card, DateTimeOffset at)
    {
        WorkMark? mark = Marks(card).LastOrDefault(each => each.At <= at);

        return mark is { Kind: WorkMarkKind.Start, Issue: { } issue } && !string.IsNullOrWhiteSpace(issue) ? issue.Trim() : null;
    }

    /// <summary>The issue of the card's latest start_work in the span, or null.</summary>
    public string? LatestIssue(StandupCard card) =>
        Marks(card).LastOrDefault(each => each.Kind == WorkMarkKind.Start && In(each.At) && !string.IsNullOrWhiteSpace(each.Issue))?.Issue?.Trim();

    private bool In(DateTimeOffset at) => at >= _from && at < _to;

    private List<WorkMark> Marks(StandupCard card) =>
        [.. records.Work.Where(mark => Same(mark.Workstream, card.Key)).OrderBy(mark => mark.At)];

    private IEnumerable<StandupMovement> Worked(StandupCard card)
    {
        List<WorkMark> marks = Marks(card);

        for (int index = 0; index < marks.Count; index++)
        {
            if (marks[index] is not { Kind: WorkMarkKind.Start, Issue: { } issue } start || string.IsNullOrWhiteSpace(issue))
            {
                continue;
            }

            DateTimeOffset? end = index + 1 < marks.Count ? marks[index + 1].At : null;

            if (start.At >= _to || end <= _from)
            {
                continue;
            }

            DateTimeOffset begun = start.At < _from ? _from : start.At;
            string since = words.Clock(start.At);
            string text = end is { } stopped && stopped <= _to
                ? $"Worked on from {since} to {words.Clock(stopped)}."
                : $"Worked on since {since}.";

            yield return new StandupMovement(begun, new StandupLine(text, $"work.jsonl: start_work {issue.Trim()} {words.At(start.At)}"), issue.Trim());
        }
    }

    private IEnumerable<StandupMovement> CardEvents(StandupCard card)
    {
        List<CardEvent> events = records.CardEvents.Where(each => Same(each.CardKey, card.Key) && In(each.AtUtc)).OrderBy(each => each.AtUtc).ToList();
        List<CardEvent> duties = events.Where(each => DutyRun().IsMatch(each.Text)).ToList();

        foreach (CardEvent? each in events.Where(each => !each.Text.StartsWith("Duty ", StringComparison.Ordinal)))
        {
            yield return new StandupMovement(each.AtUtc,
                new StandupLine($"{StandupWords.Lead(each.Text)} {words.At(each.AtUtc)}.", $"card-events.jsonl: {Clip(each.Text)}"));
        }

        if (duties.Count > 0)
        {
            yield return new StandupMovement(duties[^1].AtUtc,
                new StandupLine($"Duties ran {StandupWords.Count(duties.Count, "time", "times")}.",
                    $"card-events.jsonl: {duties.Count} duty runs finished, the last {words.At(duties[^1].AtUtc)}"));
        }
    }

    // Told to the session as "Your spec …"; the owner reads it as the card's. A spec acceptance the journal also has is
    // left to the journal, so it is shown once.
    private IEnumerable<StandupMovement> OwnerEvents(StandupCard card) =>
        records.OwnerEvents.Where(each => Same(each.CardKey, card.Key) && In(each.AtUtc))
            .Where(each => !(each.Text.StartsWith("Your spec", StringComparison.Ordinal) && SpecJournalled(card, each.AtUtc)))
            .OrderBy(each => each.AtUtc)
            .Select(each => new StandupMovement(each.AtUtc,
                new StandupLine($"{Owned(StandupWords.Lead(each.Text))} {words.At(each.AtUtc)}.", $"owner-events.jsonl: {Clip(each.Text)}")));

    private bool SpecJournalled(StandupCard card, DateTimeOffset at) =>
        records.PieceEvents.Any(each => each.Kind == PieceEventKind.SpecAccepted && card.Slug is not null && Same(each.Slug, card.Slug)
                                        && Same(each.Project, card.Project) && (each.At - at).Duration() < TimeSpan.FromMinutes(2));

    private static string Owned(string text) => text.StartsWith("Your ", StringComparison.Ordinal) ? $"Its {text["Your ".Length..]}" : text;

    private IEnumerable<StandupMovement> Reports(StandupCard card)
    {
        List<PieceEvent> journalled = records.PieceEvents.Where(each => each.Kind == PieceEventKind.Reported && Same(each.By, card.Key) && In(each.At)).ToList();

        foreach (PieceEvent? each in journalled)
        {
            yield return new StandupMovement(each.At, new StandupLine(
                $"Reported {each.Verdict ?? "back"} to {TitleOf(each.Card)} {words.At(each.At)}.", $"piece-events.jsonl: report on {each.Link}"));
        }

        foreach (Link? link in records.Links.Where(link => Same(link.From, card.Key)))
        {
            if (link.LatestReport is { } report && In(report.AtUtc) && !journalled.Any(each => Same(each.Link, link.Id)))
            {
                yield return new StandupMovement(report.AtUtc, new StandupLine(
                    $"Reported {report.Verdict ?? "back"} to {TitleOf(link.To)} {words.At(report.AtUtc)}.", $"links.json: latest report on {link.Id}"));
            }

            if (link.SatisfiedUtc is { } confirmed && In(confirmed))
            {
                yield return new StandupMovement(confirmed, new StandupLine(
                    $"You confirmed its report to {TitleOf(link.To)} {words.At(confirmed)}.", $"links.json: {link.Id} satisfied by {link.SatisfiedBy}"));
            }
        }
    }

    private IEnumerable<StandupMovement> Journal(StandupCard card)
    {
        List<PieceEvent> events = records.PieceEvents
            .Where(each => In(each.At) && (Same(each.By, card.Key)
                                           || (each.By == PieceEvent.Owner && card.Slug is not null && Same(each.Slug, card.Slug) && Same(each.Project, card.Project))))
            .OrderBy(each => each.At)
            .ToList();

        foreach (IGrouping<(PieceEventKind Kind, string? Objective), PieceEvent> ticks in events.Where(each => each.Kind is PieceEventKind.CriterionTicked or PieceEventKind.CriterionUnticked)
                     .GroupBy(each => (each.Kind, each.Objective)))
        {
            List<string> numbers = ticks.Select(each => each.Criterion ?? 0).Distinct().Order().Select(number => number.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
            DateTimeOffset last = ticks.Max(each => each.At);
            string verb = ticks.Key.Kind == PieceEventKind.CriterionTicked ? "ticked" : "unticked";
            string which = numbers.Count == 1 ? $"Criterion {numbers[0]}" : $"Criteria {StandupWords.List(numbers)}";

            yield return new StandupMovement(last, new StandupLine($"{which} of objective {ticks.Key.Objective} {verb} {words.At(last)}.",
                $"piece-events.jsonl: {numbers.Count} criteria {verb}"));
        }

        PieceEvent? note = events.LastOrDefault(each => each.Kind == PieceEventKind.StandupNote);

        foreach (PieceEvent? each in events)
        {
            string? text = each.Kind switch
            {
                PieceEventKind.Stage => $"At {each.Stage} from {words.Clock(each.At)}: {StandupWords.Sentence(each.Detail ?? string.Empty)}",
                PieceEventKind.StageSkipped => $"{each.Stage} skipped {words.At(each.At)}: {StandupWords.Sentence(each.Detail ?? string.Empty)}",
                PieceEventKind.Decision => $"Decision recorded {words.At(each.At)}: {StandupWords.Sentence(each.Text ?? string.Empty)}",
                PieceEventKind.Round => $"Round \"{each.Text}\" recorded {words.At(each.At)}, for objective {each.Objective}.",
                PieceEventKind.Waiting => $"Criterion {each.Criterion} of objective {each.Objective} set to wait {words.At(each.At)}: {StandupWords.Sentence(each.Text ?? string.Empty)}",
                PieceEventKind.ObjectiveAdded => $"Objective {each.Objective} added {words.At(each.At)}: {StandupWords.Sentence(each.Text ?? string.Empty)}",
                PieceEventKind.CriteriaSet => $"{Capital(each.Text ?? "Criteria")} of objective {each.Objective} written {words.At(each.At)}.",
                PieceEventKind.SpecAccepted => $"Spec accepted {words.At(each.At)}.",
                PieceEventKind.StandupNote when ReferenceEquals(each, note) => $"{card.Title} says: {StandupWords.Sentence(each.Text ?? string.Empty)}",
                _ => null,
            };

            if (text is not null)
            {
                yield return new StandupMovement(each.At, new StandupLine(text, $"piece-events.jsonl: {each.Kind} {words.At(each.At)}"));
            }
        }
    }

    private IEnumerable<StandupMovement> Artefacts(StandupCard card)
    {
        List<(string Name, DateTimeOffset Created)> made = card.Artefacts.Where(each => In(each.Created)).OrderBy(each => each.Created).ToList();

        if (made.Count > 0)
        {
            yield return new StandupMovement(made[^1].Created, new StandupLine(
                $"Stage files: {StandupWords.List([.. made.Select(each => $"{each.Name} {words.At(each.Created)}")])}.",
                "the piece's work folder: when each file was created"));
        }
    }

    private IEnumerable<StandupMovement> Branches(StandupCard card)
    {
        foreach (BranchMovement? branch in card.Branches.Where(branch => !branch.IsEmpty))
        {
            List<string> parts = [];

            if (branch.Cut is { } cut)
            {
                parts.Add(cut.Detail.Length == 0 ? $"cut {words.At(cut.At)}" : $"cut from {cut.Detail} {words.At(cut.At)}");
            }

            if (branch.Commits.Count == 1)
            {
                parts.Add($"1 commit{(branch.IsTrunk ? " to its folder" : string.Empty)} {words.At(branch.Commits[0].At)} (\"{branch.Commits[0].Detail}\")");
            }
            else if (branch.Commits.Count > 1)
            {
                parts.Add($"{branch.Commits.Count} commits{(branch.IsTrunk ? " to its folder" : string.Empty)} from {words.Clock(branch.Commits[0].At)} to {words.Clock(branch.Commits[^1].At)}");
            }

            foreach (IGrouping<(BranchReflogKind Kind, string Detail), BranchReflogEntry> merged in branch.Merges.GroupBy(each => (each.Kind, each.Detail)))
            {
                string what = merged.Key.Detail.Length == 0 ? "another branch"
                    : Sha().IsMatch(merged.Key.Detail) ? $"commit {merged.Key.Detail[..8]}"
                    : merged.Key.Detail;
                string verb = merged.Key.Kind == BranchReflogKind.FastForward ? "fast-forwarded" : "merged in";
                parts.Add($"{what} {verb} at {StandupWords.List([.. merged.Select(each => words.Clock(each.At))])}");
            }

            DateTimeOffset last = new[] { branch.Cut?.At, branch.Commits.LastOrDefault()?.At, branch.Merges.LastOrDefault()?.At }.Max()!.Value;

            yield return new StandupMovement(last, new StandupLine($"Branch {branch.Branch}: {string.Join("; ", parts)}.",
                branch.IsTrunk ? $"git log of {branch.Branch} in {branch.Repo}, the card's folder only" : $"git reflog of {branch.Branch} in {branch.Repo}"));
        }
    }

    private IEnumerable<StandupMovement> JiraRecorded(StandupCard card) =>
        records.WorkItems.Where(item => Same(item.Workstream, card.Key) && item.Kind == WorkItemKind.Jira && In(item.RecordedUtc))
            .Select(item => new StandupMovement(item.RecordedUtc,
                new StandupLine($"Recorded on the card {words.At(item.RecordedUtc)}.", $"work-items.json: {item.Id}"), item.Id));

    private string TitleOf(string? key) =>
        records.Cards.FirstOrDefault(card => Same(card.Key, key))?.Title ?? key ?? "its link";

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static string Clip(string text) => text.Length <= 100 ? text : $"{text[..100]}…";

    private static bool Same(string? one, string? other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex("^[0-9a-f]{40}$")]
    private static partial Regex Sha();

    [GeneratedRegex("^Duty \".*\" run \\d+ finished")]
    private static partial Regex DutyRun();
}
