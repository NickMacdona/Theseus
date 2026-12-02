using Theseus.Model.Domain;

namespace Theseus.Model.Links;

/// <summary>
/// The card Write scenarios… creates when a project has no holdout scenarios yet (1.1e AC 6c): a session allowed to write
/// in the project's holdout folder, which it works in, with the project's home in reach to read its specs. It writes
/// scenarios only, never code, and starts only when the owner starts it.
/// </summary>
/// <param name="Title">Its title.</param>
/// <param name="WorkingDirectory">The holdout folder.</param>
/// <param name="AddDirectories">The project's home, to read its specs and objectives.</param>
/// <param name="Prompt">Its opening prompt.</param>
public sealed record ScenarioWriterCard(string Title, string WorkingDirectory, IReadOnlyList<string> AddDirectories, string Prompt)
{
    /// <summary>The role every scenario-writing card has.</summary>
    public const WorkstreamRole Role = WorkstreamRole.ScenarioWriter;

    /// <summary>
    /// The slugs a writer's Checks lines may name: the project's builds, never the verifier and writer cards whose rows the
    /// project file also lists (git-22, 2026-11-23). A row whose card is not on the board is taken as a build.
    /// </summary>
    /// <param name="rows">The project file's workstream rows.</param>
    /// <param name="roleOf">A card's role by its key, or null when it is not on the board.</param>
    public static IReadOnlyList<string> BuildSlugs(IEnumerable<Projects.ProjectWorkstreamRow> rows, Func<string, WorkstreamRole?> roleOf)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(roleOf);

        return
        [
            .. rows.Where(row => !string.IsNullOrWhiteSpace(row.Slug) && roleOf(row.Workstream) is null or WorkstreamRole.None)
                .Select(row => row.Slug).Distinct(StringComparer.OrdinalIgnoreCase),
        ];
    }

    // The lines of a writer's prompt that change from start to start, or were added since older writers were made.
    private static readonly string[] ChangingLines =
        ["The project's work, by slug:", "This run is for built work", "Commit each scenario"];

    /// <summary>
    /// Whether a writer's saved prompt is one Theseus wrote: every line of it, but those that change from start to start, is
    /// a line Theseus writes today, so an older prompt, written before Checks lines, counts as its own (the BuildYourMarket
    /// writer's of 2026-11-22, seen live on 2026-11-29). Only such a prompt is rewritten before a start, so a line the owner
    /// added is never lost without a word (rubric R17; review of checks-run-by-themselves, 2026-11-29).
    /// </summary>
    /// <param name="saved">The prompt on the card.</param>
    /// <param name="today">The prompt Theseus would write today, for the same folder.</param>
    public static bool IsTheseusOwn(string? saved, string today)
    {
        ArgumentNullException.ThrowIfNull(today);

        var known = Fixed(today).ToHashSet(StringComparer.Ordinal);

        return saved is not null && Fixed(saved).All(known.Contains);
    }

    private static IEnumerable<string> Fixed(string prompt) =>
        prompt.Split('\n').Select(line => line.TrimEnd('\r'))
            .Where(line => line.Length > 0 && !ChangingLines.Any(start => line.StartsWith(start, StringComparison.Ordinal)));

    /// <summary>The scenario writer for a project.</summary>
    /// <param name="projectTitle">The project's title.</param>
    /// <param name="holdout">Its holdout folder.</param>
    /// <param name="projectHome">Its home folder, or null for a card in no project.</param>
    /// <param name="slugs">The project's pieces of work by slug, which its Checks lines name; none for a card in no project.</param>
    /// <param name="needed">
    /// The built work no test case names yet, by slug: what this run is for. Without it a writer found test cases already
    /// there and stopped, having written nothing, so no check could start (checks-run-by-themselves, 2026-11-28).
    /// </param>
    public static ScenarioWriterCard For(string projectTitle, string holdout, string? projectHome, IReadOnlyList<string>? slugs = null,
        IReadOnlyList<string>? needed = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectTitle);
        ArgumentException.ThrowIfNullOrWhiteSpace(holdout);

        var read = projectHome is null
            ? "Read the specs of the work to be judged in its records."
            : $"Read the project's project.md and the specs under {Path.Combine(projectHome, "work")}.";

        return new ScenarioWriterCard($"Write holdout scenarios for {projectTitle}", holdout, projectHome is null ? [] : [projectHome],
            string.Join(Environment.NewLine,
            [
                $"You write the holdout scenarios for {projectTitle}, in {holdout}.",
                read,
                "Write each scenario as a file there: what is set up, what is done, and what must be true afterwards, in words a verifier can check against the running work.",
                "Begin each scenario with a line \"Checks: <slug>, <slug>\" naming each piece of work it checks, by its slug; Theseus makes a verifier only for work a scenario names.",
                // Scenarios written before Checks lines name no work, so no verifier is made for them (git-22, item 7c).
                "A scenario already there without a Checks line gets one: add it, naming the work it checks, and change nothing else in it.",
                .. slugs is { Count: > 0 } ? [$"The project's work, by slug: {string.Join(", ", slugs)}."] : Array.Empty<string>(),
                .. needed is { Count: > 0 }
                    ? [$"This run is for built work that no scenario names yet: {string.Join(", ", needed)}. Write at least one scenario for each, whose Checks line names it; until one does, its independent check cannot start."]
                    : Array.Empty<string>(),
                // A run is counted as progress only when it commits or writes a record, so uncommitted scenarios read as nothing done.
                "Commit each scenario once it is written, if that folder is a git repository; never make it one.",
                $"Keep the {VerifierCard.ResultsFolder} folder for verifiers' reports. Change nothing outside {holdout}: you write scenarios, never code.",
                "When they are written, say so and stop.",
            ]));
    }
}
