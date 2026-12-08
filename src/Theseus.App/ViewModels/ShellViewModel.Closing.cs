using Theseus.Model.Duties.UseCases;
using Theseus.Model.Projects;
using Theseus.Model.Settings;

namespace Theseus.App.ViewModels;

/// <summary>
/// Close, Archive and Reopen of a project, on its board card's menu, its tab's menu and the project view's More menu
/// . The owner's alone: no session
/// tool reaches them, and a session starts none of a closed project's cards.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>
    /// Asks once before a project is closed or archived: the caption, the question and the action button; true to go on.
    /// Unset, nothing is closed.
    /// </summary>
    public Func<string, string, string, bool>? ConfirmProjectClose { get; set; }

    private ProjectClosing Closer => new(_settings, Board.OnBoard, project => Runner.Stop(project), Duties,
        key => Board.SetArchived(Board.Card(key)!, true), keys => Board.Restore(keys),
        (caption, question, action) => ConfirmProjectClose?.Invoke(caption, question, action) == true,
        text => Notice = text, () => _clock.UtcNow)
    {
        Changed = Refresh,
        OthersOf = name => [.. Board.Cards.Where(card => string.Equals(card.Workstream.Project, name, StringComparison.OrdinalIgnoreCase))
            .Select(card => card.Key)],
        StopCards = keys => BeginStop(StepsFor(Board.CardsOf(keys))),
    };

    private bool IsProjectClosed(string project) => ProjectClosures.IsClosed(_settings.Read(), project);

    /// <summary>Close or Archive of a project by name, from wherever it was asked; the view goes back to the board if it was open.</summary>
    private void PutProjectAway(string name, ProjectClosureKind kind)
    {
        if (Board.ProjectCards.FirstOrDefault(card => string.Equals(card.Name, name, StringComparison.OrdinalIgnoreCase)
                                                      && card is { IsOpenProject: true }) is not { } project)
        {
            return;
        }

        bool wasOpen = string.Equals(_openProjectName, name, StringComparison.OrdinalIgnoreCase);

        if (Closer.Close(project.OnBoard, kind) && wasOpen)
        {
            CloseProject();
        }
    }

    /// <summary>
    /// Gives a project card its Close, Archive and Reopen, and its closure; true when it is put away, so the board leaves it
    /// out of the tabs, the waits count and the overnight queue.
    /// </summary>
    private bool WireClosure(ProjectCardViewModel card, string name)
    {
        card.CloseCommand ??= _commands.Track(new Command(_ => PutProjectAway(name, ProjectClosureKind.Closed), _ => card.IsOpenProject, card));
        card.ArchiveCommand ??= _commands.Track(new Command(_ => PutProjectAway(name, ProjectClosureKind.Archived), _ => card.IsOpenProject, card));
        card.ReopenCommand ??= _commands.Track(new Command(_ => Closer.Reopen(name, card.Title), _ => card.IsPutAway, card));
        card.Closure = ProjectClosures.Of(_settings.Read(), name);

        if (card.Closure is null)
        {
            return false;
        }

        if (card.Waiting.Count > 0)
        {
            card.Waiting = [];
        }

        return true;
    }

    /// <summary>Archives the cards of each archived project whose sessions have ended since the last refresh.</summary>
    private void ArchiveDueCards(IReadOnlyList<ProjectCardViewModel> projects)
    {
        foreach (ProjectCardViewModel? project in projects.Where(project => project.Closure is { Kind: ProjectClosureKind.Archived }))
        {
            Closer.ArchiveDue(project.Name, project.MemberKeys);
        }
    }
}
