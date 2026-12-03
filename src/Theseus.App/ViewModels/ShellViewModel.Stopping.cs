using Theseus.Model.Duties.UseCases;
using Theseus.Model.Locks;
using Theseus.Model.Projects;
using Theseus.Model.Settings;

namespace Theseus.App.ViewModels;

/// <summary>
/// Stop the project and Start the project. They are on the project card's ▶ and ■,
/// the project's tab, the toolbar and the Project menu. They are the owner's alone: no session tool reaches them.
/// </summary>
public sealed partial class ShellViewModel
{
    private HashSet<string> _stopped = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _canStop = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The machine's lock book, so Stop the project can release a stopped card's holds; null releases none.</summary>
    public LockBook? LockBook { get; set; }

    private ProjectShutdown Stopper => new(_settings, Board.OnBoard, project => Runner.Stop(project), Duties,
        (caption, question, action) => ConfirmProjectClose?.Invoke(caption, question, action) == true,
        text => Notice = text, () => _clock.UtcNow)
    {
        Changed = Refresh,
        OthersOf = name => [.. Board.Cards.Where(card => string.Equals(card.Workstream.Project, name, StringComparison.OrdinalIgnoreCase))
            .Select(card => card.Key)],
        StopCards = keys => BeginStop(StepsFor(Board.CardsOf(keys))),
        Tickets = () => LockBook?.Snapshot() ?? [],
        Release = (card, session) => LockBook is { } book ? CardLocks.Release(book, card, session, id => Sessions.Find(id) is not null) : 0,
    };

    /// <summary>
    /// Gives a project card its ▶ and ■ as Start the project and Stop the project, before the runner's own. ■ asks once,
    /// then stops, pauses and releases. ▶ resumes what the stop paused, then starts the run state as before (the runner
    /// resumes on every Start path). Whether each can run is worked out once per refresh, not on every requery: it reads
    /// the settings and the lock book.
    /// </summary>
    private void WireStopping(ProjectCardViewModel card, Func<bool> canLaunch)
    {
        card.StopCommand ??= _commands.Track(new Command(_ => Stopper.Stop(card.OnBoard), _ => _canStop.Contains(card.Name), card));
        card.StartCommand ??= _commands.Track(new Command(_ => Runner.Start(card.OnBoard),
            _ => (card.StartPlan is { CanStart: true } && canLaunch()) || _stopped.Contains(card.Name), card));
    }

    /// <summary>
    /// Once per refresh: releases the locks of each stopped project's cards whose sessions have ended, and works out which
    /// projects are stopped and which have anything to stop.
    /// </summary>
    private void RefreshStopping(IReadOnlyList<ProjectCardViewModel> projects)
    {
        ProjectShutdown stopper = Stopper;
        TheseusSettings settings = _settings.Read();

        if (settings.StoppedProjects.Count > 0)
        {
            foreach (ProjectCardViewModel project in projects)
            {
                stopper.ReleaseDue(project.Name, project.MemberKeys);
            }

            settings = _settings.Read();
        }

        _stopped = [.. projects.Where(project => ProjectStops.IsStopped(settings, project.Name)).Select(project => project.Name)];
        _canStop = [.. projects.Where(project => stopper.CanStop(project.OnBoard)).Select(project => project.Name)];
        _commands.RaiseAll();
    }
}
