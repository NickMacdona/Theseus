using Theseus.Model.Locks;
using Theseus.Model.Projects;
using Theseus.Model.Projects.UseCases;
using Theseus.Model.Settings;

namespace Theseus.Model.Duties.UseCases;

/// <summary>
/// Stop the project and its Start, for the owner only. It asks once. Then it stops the running cards through the
/// project's own Stop, so their run state is kept, and pauses the project's duties as Theseus pauses them, so no session
/// lifts the pause, along with its overnight queue. Once each card's session has ended, it releases that card's session
/// holds and queue places. A process hold is never released, since it ends with its run. The project stays open, and
/// Start the project resumes exactly what the stop paused.
/// </summary>
public sealed class ProjectShutdown
{
    private readonly ISettingsStore _settings;
    private readonly Func<string, CardOnBoard?> _cardOf;
    private readonly Action<ProjectOnBoard> _stop;
    private readonly DutyBook? _duties;
    private readonly Func<string, string, string, bool> _confirm;
    private readonly Action<string> _notice;
    private readonly Func<DateTimeOffset> _now;

    /// <summary>Creates the shutdown.</summary>
    /// <param name="settings">Where stops are kept.</param>
    /// <param name="cardOf">The board card with a key, or null.</param>
    /// <param name="stop">The project's run-state Stop: records its run state and asks its running cards to hand over.</param>
    /// <param name="duties">The duties, or null when there are none.</param>
    /// <param name="confirm">Asks once: caption, question and the action button; true to go on.</param>
    /// <param name="notice">The status bar.</param>
    /// <param name="now">The time now.</param>
    public ProjectShutdown(ISettingsStore settings, Func<string, CardOnBoard?> cardOf, Action<ProjectOnBoard> stop,
        DutyBook? duties, Func<string, string, string, bool> confirm, Action<string> notice, Func<DateTimeOffset> now)
    {
        _settings = settings;
        _cardOf = cardOf;
        _stop = stop;
        _duties = duties;
        _confirm = confirm;
        _notice = notice;
        _now = now;
    }

    /// <summary>The keys of a project's cards no row of its file names, such as its verifier cards; null adds none.</summary>
    public Func<string, IReadOnlyList<string>>? OthersOf { get; init; }

    /// <summary>Asks cards' sessions, by key, to hand over and stop: for the others the project's Stop does not cover.</summary>
    public Action<IReadOnlyList<string>>? StopCards { get; init; }

    /// <summary>Every lock ticket now; none when there is no lock book.</summary>
    public Func<IReadOnlyList<LockTicket>> Tickets { get; init; } = () => [];

    /// <summary>Releases a stopped card's releasable tickets, by key and session; how many ended.</summary>
    public Func<string, string?, int> Release { get; init; } = (_, _) => 0;

    /// <summary>Called when a project was stopped or started, so the board shows it at once; null does nothing.</summary>
    public Action? Changed { get; init; }

    /// <summary>Whether Stop the project has anything to do: a card running, a live duty, the queue on, or a lock to release.</summary>
    public bool CanStop(ProjectOnBoard project)
    {
        ArgumentNullException.ThrowIfNull(project);

        ProjectStopScope members = MembersOf(project);

        return project.StopPlan is { CanStop: true }
               || members.AnyRunning
               || members.DutiesToPause().Count > 0
               || _settings.Read().Duties.QueueIsOn(project.Name)
               || Owned(members.Keys).Any(CardLocks.Releasable);
    }

    /// <summary>What Stop the project would do, as its confirmation says it.</summary>
    public ProjectStopConfirmation Plan(ProjectOnBoard project)
    {
        ArgumentNullException.ThrowIfNull(project);

        IReadOnlyList<string> running = project.StopPlan?.Keys ?? [];
        ProjectStopScope members = MembersOf(project);
        List<LockTicket> tickets = Owned(members.Keys);

        return ProjectStopConfirmation.For(project.Title, members.Cards(running), members.DutiesToPause().Count,
            _settings.Read().Duties.QueueIsOn(project.Name),
            holds: tickets.Count(ticket => ticket.IsHolder && CardLocks.Releasable(ticket)),
            places: tickets.Count(ticket => !ticket.IsHolder),
            runs: tickets.Count(ticket => ticket.IsHolder && !CardLocks.Releasable(ticket)));
    }

    /// <summary>Stop the project: asks once, then stops, pauses and releases as the type says. False when the owner cancelled.</summary>
    public bool Stop(ProjectOnBoard project)
    {
        ArgumentNullException.ThrowIfNull(project);

        ProjectStopConfirmation plan = Plan(project);

        if (!_confirm(plan.Caption, plan.Question, plan.Action))
        {
            return false;
        }

        _stop(project);

        ProjectStopScope members = MembersOf(project);
        List<string> others = members.RunningOutside(project.StopPlan?.Keys ?? []);

        if (others.Count > 0)
        {
            StopCards?.Invoke(others);

            // In its run state too, so Start the project brings them back as the confirmation says.
            TheseusSettings read = _settings.Read();
            Dictionary<string, IReadOnlyList<string>> states = new Dictionary<string, IReadOnlyList<string>>(read.ProjectRunStates, StringComparer.OrdinalIgnoreCase);
            states[project.Name] = [.. (states.GetValueOrDefault(project.Name) ?? []).Union(others, StringComparer.OrdinalIgnoreCase)];
            _settings.Write(read with { ProjectRunStates = states });
        }

        List<string> paused = new List<string>();

        foreach (Duty duty in members.DutiesToPause())
        {
            if (_duties!.Pause(duty.Id, Duty.Theseus, "its project is stopped") is { PausedBy: Duty.Theseus })
            {
                paused.Add(duty.Id);
            }
        }

        _settings.Write(ProjectStops.Stop(_settings.Read(), project.Name,
            new ProjectStopping(_now()) { PausedDuties = paused, PendingLockCards = members.Keys }));

        ReleaseDue(project.Name, project.MemberKeys);
        _notice($"Stopping {project.Title}: its cards hand over and stop, and their locks are released as each one does.");
        Changed?.Invoke();

        return true;
    }

    /// <summary>
    /// Releases the locks of each stopped card whose session has ended, once, and takes it off the pending list. Run after
    /// a stop and on each refresh, so a card handing over is released once it has.
    /// </summary>
    public void ReleaseDue(string name, IReadOnlyList<string>? memberKeys = null)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (ProjectStops.Of(_settings.Read(), name) is not { PendingLockCards.Count: > 0 } stopping)
        {
            return;
        }

        List<string> done = new List<string>();

        foreach (string key in stopping.PendingLockCards)
        {
            CardOnBoard? card = _cardOf(key);

            if (card is { HasSession: true })
            {
                continue;
            }

            if (CardLocks.Of(Tickets(), key, card?.LastSessionId).Any(CardLocks.Releasable))
            {
                Release(key, card?.LastSessionId);
            }

            done.Add(key);
        }

        if (done.Count > 0)
        {
            _settings.Write(ProjectStops.Released(_settings.Read(), name, done));
        }
    }

    /// <summary>Start the project's half: resumes the duties and queue the stop paused, and no pause the owner set. False when it was not stopped.</summary>
    public bool Resume(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        (TheseusSettings settings, ProjectStopping? stopping) = ProjectStops.Resume(_settings.Read(), name);

        if (stopping is null)
        {
            return false;
        }

        _settings.Write(settings);

        foreach (string id in stopping.PausedDuties)
        {
            if (_duties?.Get(id) is { PausedBy: Duty.Theseus })
            {
                _duties.Resume(id);
            }
        }

        Changed?.Invoke();

        return true;
    }

    private ProjectStopScope MembersOf(ProjectOnBoard project) =>
        new(_cardOf, _duties, project.MemberKeys, OthersOf?.Invoke(project.Name));

    private List<LockTicket> Owned(IReadOnlyList<string> members)
    {
        IReadOnlyList<LockTicket> tickets = Tickets();

        return
        [
            .. members.SelectMany(key => CardLocks.Of(tickets, key, _cardOf(key)?.LastSessionId))
                .DistinctBy(ticket => ticket.Token, StringComparer.Ordinal),
        ];
    }
}
