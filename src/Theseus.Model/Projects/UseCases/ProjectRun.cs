using Theseus.Model.Domain;
using Theseus.Model.Settings;

namespace Theseus.Model.Projects.UseCases;

/// <summary>
/// Starts and stops a whole project. Stop records the project's run state, the cards with a session at that moment, then
/// asks each to stop; Start starts exactly that run state, or a never-stopped project's first card, with no list to tick.
/// A card leaves the run state once it has really launched (<see cref="Started"/>) or turned out unable to start, so a
/// start that is cancelled or refused loses nothing. The run state is kept in the settings, so it survives a restart of
/// Theseus and of the machine. What it starts and stops goes through the board's own start and stop.
/// </summary>
public sealed class ProjectRun
{
    private readonly Func<string, CardOnBoard?> _cardOf;
    private readonly ISettingsStore _settings;
    private readonly Action<IReadOnlyList<Workstream>> _start;
    private readonly Action<IReadOnlyList<string>> _stop;
    private readonly Action<string> _notice;
    private readonly Action? _changed;
    private readonly Action<ProjectOnBoard>? _makeLead;

    /// <summary>Creates the project run.</summary>
    /// <param name="cardOf">The board card with a key, or null.</param>
    /// <param name="settings">Where run states are kept.</param>
    /// <param name="start">Starts workstreams, as a card's Start does.</param>
    /// <param name="stop">Asks cards' sessions, by key, to write a handover and stop, as a card's Stop does.</param>
    /// <param name="notice">Says in the status bar which cards a Start skipped, and why.</param>
    /// <param name="changed">Called when a run state changed, so the board shows it at once; null does nothing.</param>
    /// <param name="makeLead">Makes and starts the lead card of a project with no workstream row; null does nothing.</param>
    public ProjectRun(Func<string, CardOnBoard?> cardOf, ISettingsStore settings,
        Action<IReadOnlyList<Workstream>> start, Action<IReadOnlyList<string>> stop, Action<string> notice,
        Action? changed = null, Action<ProjectOnBoard>? makeLead = null)
    {
        _makeLead = makeLead;
        _changed = changed;
        _cardOf = cardOf;
        _settings = settings;
        _start = start;
        _stop = stop;
        _notice = notice;
    }

    /// <summary>
    /// Resumes what a full stop of the project paused, by project name; true when it had been stopped. Null resumes nothing.
    /// </summary>
    public Func<string, bool>? Resuming { get; init; }

    /// <summary>Start on a project.</summary>
    public void Start(ProjectOnBoard project)
    {
        ArgumentNullException.ThrowIfNull(project);

        // A project stopped with nothing running comes back as it was: its duties and queue, and no card it was not running.
        if (Resuming?.Invoke(project.Name) == true && !project.IsStopped)
        {
            _changed?.Invoke();

            return;
        }

        if (project.StartPlan is { CanStart: false, Skipped.Count: 0 } nothing)
        {
            _notice(nothing.ToolTip);

            return;
        }

        StartSelected([], [project]);
    }

    /// <summary>
    /// Start selected: each selected project as a whole, and the selected cards no selected project covers, so a card in
    /// both is started once, through its project. A run state's cards that cannot start now leave it at once; the rest
    /// leave it as they launch. A project with nothing to start says why.
    /// </summary>
    public void StartSelected(IReadOnlyList<Workstream> cards, IReadOnlyList<ProjectOnBoard> projects)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(projects);

        projects = [.. projects.Where(project => !(Resuming?.Invoke(project.Name) == true && !project.IsStopped))];

        foreach (ProjectOnBoard leadless in projects.Where(project => project.StartPlan is { MakesLead: true }))
        {
            _makeLead?.Invoke(leadless);
        }

        projects = [.. projects.Where(project => project.StartPlan is not { MakesLead: true })];

        List<ProjectOnBoard> planned = projects.Where(project => project.StartPlan is not null).ToList();
        IReadOnlyList<Workstream> chosen = ChooseSelected(cards, projects);
        List<string> skipped = planned.SelectMany(project => project.StartPlan!.Skipped).ToList();
        List<string> unstartable = planned.Where(project => project.IsStopped)
            .SelectMany(project => project.StartPlan!.Entries.Where(entry => !entry.Starts).Select(entry => entry.Key))
            .ToList();

        if (unstartable.Count > 0 && Started(unstartable))
        {
            _changed?.Invoke();
        }

        if (chosen.Count > 0)
        {
            _start(chosen);
        }

        if (skipped.Count > 0)
        {
            _notice($"Not started: {string.Join("; ", skipped)}.");
        }
    }

    /// <summary>
    /// Takes cards out of every run state, once they have launched or cannot start; a run state left empty is removed, so
    /// its project is no longer stopped. True when anything changed.
    /// </summary>
    public bool Started(IReadOnlyCollection<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        TheseusSettings read = _settings.Read();
        Dictionary<string, IReadOnlyList<string>> states = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        bool changed = false;

        foreach ((string project, IReadOnlyList<string> state) in read.ProjectRunStates)
        {
            List<string> left = state.Where(key => !keys.Contains(key, StringComparer.OrdinalIgnoreCase)).ToList();
            changed |= left.Count != state.Count;

            if (left.Count > 0)
            {
                states[project] = left;
            }
        }

        if (changed)
        {
            _settings.Write(read with { ProjectRunStates = states });
        }

        return changed;
    }

    /// <summary>What Start selected starts: the selected cards no selected project covers, then each project's cards.</summary>
    public IReadOnlyList<Workstream> ChooseSelected(IReadOnlyList<Workstream> cards, IReadOnlyList<ProjectOnBoard> projects)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(projects);

        HashSet<string> covered = Covered(projects);

        return
        [
            .. cards.Where(card => !covered.Contains(card.Key))
                .Concat(projects.Where(project => project.StartPlan is { CanStart: true })
                    .SelectMany(project => project.StartPlan!.Keys)
                    .Select(_cardOf)
                    .OfType<CardOnBoard>()
                    .Select(card => card.Workstream))
                .DistinctBy(workstream => workstream.Key, StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>Stop on a project: records its run state, then stops its sessions.</summary>
    public void Stop(ProjectOnBoard project)
    {
        ArgumentNullException.ThrowIfNull(project);

        Remember([project]);

        if (StopSelected([], [project]) is { Count: > 0 } keys)
        {
            _stop(keys);
        }
    }

    /// <summary>
    /// The keys of what Stop selected stops: the selected cards no selected project covers, and each selected project's
    /// cards with a session open, each once. It records nothing: <see cref="Remember"/> does, when the stop is made.
    /// </summary>
    public IReadOnlyList<string> StopSelected(IReadOnlyList<string> cards, IReadOnlyList<ProjectOnBoard> projects)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(projects);

        HashSet<string> covered = Covered(projects);

        return
        [
            .. cards.Where(key => !covered.Contains(key))
                .Concat(projects.SelectMany(project => project.StopPlan?.Keys ?? []).Where(key => _cardOf(key) is not null))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>
    /// Records the run state of each of these projects that has a session to stop, added to any run state it already has,
    /// so a card started by hand in between and stopped again does not lose the others.
    /// </summary>
    public void Remember(IReadOnlyList<ProjectOnBoard> projects)
    {
        ArgumentNullException.ThrowIfNull(projects);

        List<ProjectOnBoard> stopping = projects.Where(project => project.StopPlan is { CanStop: true }).ToList();

        if (stopping.Count == 0)
        {
            return;
        }

        TheseusSettings settings = _settings.Read();
        Dictionary<string, IReadOnlyList<string>> states = new Dictionary<string, IReadOnlyList<string>>(settings.ProjectRunStates, StringComparer.OrdinalIgnoreCase);

        foreach (ProjectOnBoard project in stopping)
        {
            states[project.Name] = [.. (states.GetValueOrDefault(project.Name) ?? []).Union(project.StopPlan!.Keys, StringComparer.OrdinalIgnoreCase)];
        }

        _settings.Write(settings with { ProjectRunStates = states });
        _changed?.Invoke();
    }

    private static HashSet<string> Covered(IReadOnlyList<ProjectOnBoard> projects) =>
        projects.SelectMany(project => project.MemberKeys).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
