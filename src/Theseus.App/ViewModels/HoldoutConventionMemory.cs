using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// The home clone found for each project, kept so the records are read again only if it goes, and the inputs a lookup
/// finds conventions from. Used on the window's thread; the lookups it makes may be asked from any.
/// </summary>
public sealed class HoldoutConventionMemory
{
    private readonly Dictionary<string, string> _homeClones = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _loggedClones = new(StringComparer.OrdinalIgnoreCase);
    private readonly Action<string, object?[]> _log;

    /// <summary>A memory that logs each change of clone with <paramref name="log"/>: a message template and its values.</summary>
    public HoldoutConventionMemory(Action<string, object?[]> log) => _log = log;

    /// <summary>
    /// A lookup over these projects: the clone of each home code repo (the first in its Repos table, found among the
    /// folders its building cards work in, the worktrees folder, then the paths its records name), and the holdout
    /// repository its project.md records.
    /// </summary>
    /// <param name="projects">The projects to cover.</param>
    /// <param name="readingOf">A project's file as last read, or null.</param>
    /// <param name="membersOf">The cards a project's file has named.</param>
    /// <param name="cards">Every card on the board.</param>
    /// <param name="worktreesFolder">The worktrees folder from Options, or empty.</param>
    public HoldoutConventionLookup LookupFor(IEnumerable<string> projects, Func<string, ProjectFileReading?> readingOf,
        Func<string, IReadOnlySet<string>> membersOf, IReadOnlyList<Workstream> cards, string worktreesFolder) =>
        new(projects.Where(project => project.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(project => project, project =>
        {
            ProjectFileReading? reading = readingOf(project);
            IReadOnlySet<string> members = membersOf(project);
            // Only cards that build: a verifier, scenario writer or updater works in or beside a holdout (review of PR 7, 4).
            List<string> folders = [.. cards
                .Where(card => card.Role == WorkstreamRole.None
                               && (members.Contains(card.Key) || string.Equals(card.Project, project, StringComparison.OrdinalIgnoreCase)))
                .SelectMany(card => new[] { card.WorkingDirectory }.Concat(card.AddDirectories))];

            return new HoldoutConventionInput(reading?.Text, reading?.Folder, folders, worktreesFolder, _homeClones.GetValueOrDefault(project));
        }, StringComparer.OrdinalIgnoreCase));

    /// <summary>A project's convention from a lookup made for it, remembered as <see cref="Remember"/> does.</summary>
    public HoldoutConvention Of(HoldoutConventionLookup lookup, string project)
    {
        ArgumentNullException.ThrowIfNull(lookup);

        HoldoutConvention convention = lookup.Of(project);
        Remember(lookup);

        return convention;
    }

    /// <summary>Keeps each home clone a lookup found, and logs a project whose clone changed.</summary>
    public void Remember(HoldoutConventionLookup lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);

        foreach ((string project, HoldoutConventionInput input, HoldoutConventionFound found) in lookup.Found.Where(each => each.Found.FoundBy is not null))
        {
            HoldoutConvention convention = found.Convention;
            string line = convention.HomeClone ?? "none";

            if (!_loggedClones.TryGetValue(project, out string? said) || said != line)
            {
                _loggedClones[project] = line;
                _log("Holdout convention for {Project}: home clone {Clone} found via {FoundBy} (worktrees folder '{Worktrees}', recorded {Recorded})",
                    [project, line, found.FoundBy, input.WorktreesFolder, convention.Recorded is null ? "none" : convention.Recorded.Name ?? "<repo>-holdout"]);
            }

            if (convention.HomeClone is { } clone)
            {
                _homeClones[project] = clone;
            }
        }
    }
}
