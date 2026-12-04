using System.IO;
using Theseus.Model.Domain;
using Theseus.Model.Links;

namespace Theseus.App.ViewModels;

/// <summary>
/// Whether Independent check can run for a card, why not, and the way on (1.1e AC 6a, 6c), from each project's holdout
/// folder as last read. The folders are looked at once per refresh, not on every command query, since a chosen folder may
/// be slow to reach (review of PR 2b, finding 3); the shell asks this and nothing else.
/// </summary>
public sealed class HoldoutChecks
{
    private readonly string? _localAppData;
    private readonly Lock _namesGate = new();
    private HoldoutReading _read = HoldoutReading.Empty;
    private Func<string, HoldoutConvention> _convention = _ => HoldoutConvention.None;

    /// <summary>Creates the checks.</summary>
    /// <param name="localAppData">Where default holdout folders go, for tests; null for the user's own.</param>
    public HoldoutChecks(string? localAppData = null) => _localAppData = localAppData;

    /// <summary>
    /// Finds each project's holdout folder in the order of <see cref="HoldoutLocation.Find"/>: chosen for the project, the
    /// repository its project.md records, a folder beside the home repo's clone, Theseus's own; and which have a
    /// scenario-writing card already, so Write scenarios… is not offered twice (review, finding 8).
    /// </summary>
    /// <param name="chosenByProject">The folders chosen per project.</param>
    /// <param name="convention">A project's home clone and recorded holdout repository.</param>
    /// <param name="cards">The board's cards, whose projects are looked up.</param>
    public void Refresh(IReadOnlyDictionary<string, string> chosenByProject, Func<string, HoldoutConvention> convention,
        IEnumerable<Workstream> cards) =>
        Apply(Read(chosenByProject, convention, cards), convention);

    /// <summary>
    /// What <see cref="Refresh"/> finds, read from disk and kept nowhere, so it can run off the window's thread; the
    /// convention must be safe to ask from there.
    /// </summary>
    /// <param name="chosenByProject">The folders chosen per project.</param>
    /// <param name="convention">A project's home clone and recorded holdout repository.</param>
    /// <param name="cards">The board's cards, whose projects are looked up.</param>
    public HoldoutReading Read(IReadOnlyDictionary<string, string> chosenByProject, Func<string, HoldoutConvention> convention,
        IEnumerable<Workstream> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(convention);

        List<Workstream> all = cards.ToList();
        Dictionary<string, string> chosen = new(chosenByProject, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, (HoldoutLocation Location, bool HasScenarios)> byProject = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, IReadOnlySet<string>> checkedWork = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> unread = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string?> beside = new(StringComparer.OrdinalIgnoreCase);

        foreach (string? project in all.Select(card => card.Project ?? string.Empty).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            HoldoutLocation location = Locate(project, chosen, convention);
            byProject[project] = (location, location.HasScenarios);
            IReadOnlySet<string>? named = location.IsMissing ? null : location.HasScenarios ? Checked(location) : new HashSet<string>();

            if (named is null)
            {
                unread.Add(project);
            }

            checkedWork[project] = named ?? new HashSet<string>();

            if (project.Length > 0)
            {
                beside[project] = convention(project).BesideRepo;
            }
        }

        HashSet<string> beingWritten = new(all.Where(card => card is { Role: WorkstreamRole.ScenarioWriter, IsArchived: false })
            .Select(writer => Path.TrimEndingDirectorySeparator(writer.WorkingDirectory)), StringComparer.OrdinalIgnoreCase);

        return new HoldoutReading(chosen, byProject, checkedWork, beingWritten, unread, beside);
    }

    /// <summary>Takes a reading as the folders in force, on the window's thread.</summary>
    /// <param name="reading">What <see cref="Read"/> found.</param>
    /// <param name="convention">Asked later for a project the reading did not cover.</param>
    public void Apply(HoldoutReading reading, Func<string, HoldoutConvention> convention)
    {
        ArgumentNullException.ThrowIfNull(reading);

        _read = reading;
        _convention = convention;
    }

    /// <summary>A card's holdout folder.</summary>
    public HoldoutLocation LocationOf(Workstream card)
    {
        ArgumentNullException.ThrowIfNull(card);

        return _read.ByProject.TryGetValue(card.Project ?? string.Empty, out (HoldoutLocation Location, bool HasScenarios) known) ? known.Location : Locate(card.Project);
    }

    /// <summary>A project's holdout folder, by its folder name, as last refreshed.</summary>
    public HoldoutLocation LocationOfProject(string project) =>
        _read.ByProject.TryGetValue(project, out (HoldoutLocation Location, bool HasScenarios) known) ? known.Location : Locate(project);

    /// <summary>Why Independent check cannot run for this card, or null when it can.</summary>
    public string? WhyCannotVerify(Workstream card, string title)
    {
        ArgumentNullException.ThrowIfNull(card);

        if (card.IsArchived)
        {
            return $"{title} is archived";
        }

        if (card.Role != WorkstreamRole.None)
        {
            return $"{title} checks or writes holdout scenarios itself";
        }

        (HoldoutLocation? location, bool hasScenarios) = Known(card);

        if (location.IsMissing)
        {
            return location.Source != HoldoutSource.Recorded
                ? $"The holdout folder {location.Folder} is missing"
                : location.Folder.Length == 0
                    ? "project.md records a holdout repository, but the home repo's clone is not found, so neither is it"
                    : $"project.md records a holdout repository, but no clone was found at {location.Folder}: clone it there, or choose a folder in Project properties";
        }

        if (!hasScenarios)
        {
            return "No holdout scenarios for this project yet";
        }

        return IsNamed(card)
            ? null
            : $"No holdout scenario names {NameOf(card)}: a scenario says which work it checks in a line such as \"Checks: {NameOf(card)}\"";
    }

    // A build is named by its piece's slug, or by its card's key for a card with no slug.
    private static string NameOf(Workstream card) => card.Slug ?? card.Key;

    /// <summary>
    /// Whether a scenario's Checks line names this card's work, or null when its project's folder could not be read, so a
    /// verifier is not judged stranded on a folder that is only out of reach (review of the follow-ups, M2).
    /// </summary>
    public bool? Names(Workstream card)
    {
        ArgumentNullException.ThrowIfNull(card);

        return _read.Unread.Contains(card.Project ?? string.Empty) || !_read.CheckedWork.ContainsKey(card.Project ?? string.Empty) ? null : IsNamed(card);
    }

    /// <summary>Whether a scenario's Checks line names this card's work, from the folders as last refreshed.</summary>
    public bool IsNamed(Workstream card) =>
        _read.CheckedWork.TryGetValue(card.Project ?? string.Empty, out IReadOnlySet<string>? named)
        && new[] { card.Slug, card.Key }.OfType<string>().Any(named.Contains);

    // The names read last time from each folder, kept while its scenarios are unchanged: a refresh comes on every change
    // to the session registry, and reading every scenario each time held up the board (review of the auto-start).
    private readonly Dictionary<string, (string Stamp, IReadOnlySet<string> Named)> _namesRead = new(StringComparer.OrdinalIgnoreCase);

    private IReadOnlySet<string>? Checked(HoldoutLocation location)
    {
        try
        {
            string stamp = location.ScenariosStamp();

            lock (_namesGate)
            {
                if (_namesRead.TryGetValue(location.Folder, out (string Stamp, IReadOnlySet<string> Named) read) && read.Stamp == stamp)
                {
                    return read.Named;
                }
            }

            IReadOnlySet<string> named = location.CheckedWork();

            lock (_namesGate)
            {
                _namesRead[location.Folder] = (stamp, named);
            }

            return named;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The way on from a disabled Verify: set a missing chosen folder, or write the first scenarios.</summary>
    public HoldoutWayOn WayOn(Workstream card)
    {
        ArgumentNullException.ThrowIfNull(card);

        if (card.IsArchived || card.Role != WorkstreamRole.None)
        {
            return HoldoutWayOn.None;
        }

        (HoldoutLocation? location, bool hasScenarios) = Known(card);

        if (location.IsMissing)
        {
            return HoldoutWayOn.SetFolder;
        }

        return (hasScenarios && IsNamed(card)) || _read.BeingWritten.Contains(Path.TrimEndingDirectorySeparator(location.Folder))
            ? HoldoutWayOn.None
            : HoldoutWayOn.WriteScenarios;
    }

    private (HoldoutLocation Location, bool HasScenarios) Known(Workstream card) =>
        _read.ByProject.TryGetValue(card.Project ?? string.Empty, out (HoldoutLocation Location, bool HasScenarios) known) ? known : (Locate(card.Project), false);

    /// <summary>The folders in force, one per project on the board and one for ad hoc cards, as the guard is to cover them.</summary>
    public IReadOnlyList<HoldoutFolderEntry> Entries =>
        [.. _read.ByProject.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => new HoldoutFolderEntry(pair.Key.Length == 0 ? HoldoutLocation.AdHocFolder : pair.Key, pair.Value.Location.Folder,
                pair.Value.Location.Source))];

    /// <summary>
    /// The folders the holdout guard is to cover: each in force that has a place, and also a <c>&lt;repo&gt;-holdout</c> folder
    /// beside the home repo when another folder took precedence, since scenarios may still be in it (review, finding 1).
    /// </summary>
    public IReadOnlyList<HoldoutFolderEntry> GuardedEntries =>
        [.. Entries.Where(entry => entry.Folder.Length > 0),
            .. _read.BesideRepo.Where(each => each.Value is not null
                                              && !string.Equals(each.Value, _read.ByProject[each.Key].Location.Folder, StringComparison.OrdinalIgnoreCase))
                .OrderBy(each => each.Key, StringComparer.OrdinalIgnoreCase)
                .Select(each => new HoldoutFolderEntry(each.Key, each.Value!, HoldoutSource.BesideRepo))];

    private HoldoutLocation Locate(string? project) => Locate(project, _read.ChosenByProject, _convention);

    private HoldoutLocation Locate(string? project, IReadOnlyDictionary<string, string> chosenByProject, Func<string, HoldoutConvention> convention) =>
        string.IsNullOrEmpty(project)
            ? HoldoutLocation.Find(null, null, null, _localAppData)
            : HoldoutLocation.Find(project, chosenByProject.GetValueOrDefault(project), convention(project), _localAppData);
}
