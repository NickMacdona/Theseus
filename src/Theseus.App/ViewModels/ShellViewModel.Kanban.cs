using System.Diagnostics;
using System.Windows.Threading;
using System.Windows.Input;
using Theseus.Model.Colour;
using Theseus.Model.Diagnostics;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>
/// The projects kanban in the All projects tab (projects-kanban spec AC 1 to 4, 21). Each refresh keeps what it read of
/// every project; the kanban is built from that only while the tab is open, since it builds a project view per project,
/// and is replaced only when what it draws changed.
/// </summary>
public sealed partial class ShellViewModel
{
    private IReadOnlyList<KanbanProjectRead> _kanbanReads = [];
    private RelayCommand? _kanbanShowsClosed;
    private RelayCommand? _kanbanFoldAll;
    private RelayCommand? _kanbanUnfoldAll;

    /// <summary>View › Show closed projects: closed and archived projects get rows of their own on All projects.</summary>
    public RelayCommand KanbanShowsClosedCommand => _kanbanShowsClosed ??= new RelayCommand(_ =>
        {
            if (AllProjectsView is KanbanViewModel kanban)
            {
                kanban.SetShowsClosed(!kanban.ShowsClosed);
                Raise(nameof(KanbanShowsClosed));
                BuildKanban(force: true);
            }
        }, _ => IsAllProjectsOpen);

    /// <summary>Whether All projects shows closed and archived projects, for the menu item's tick.</summary>
    public bool KanbanShowsClosed => _settings.Read().KanbanShowsClosed;

    /// <summary>View › Fold all rows, on All projects.</summary>
    public RelayCommand KanbanFoldAllCommand => _kanbanFoldAll ??= new RelayCommand(
        _ => (AllProjectsView as KanbanViewModel)?.FoldAllCommand.Execute(null), _ => IsAllProjectsOpen);

    /// <summary>View › Unfold all rows, on All projects.</summary>
    public RelayCommand KanbanUnfoldAllCommand => _kanbanUnfoldAll ??= new RelayCommand(
        _ => (AllProjectsView as KanbanViewModel)?.UnfoldAllCommand.Execute(null), _ => IsAllProjectsOpen);

    /// <summary>Keeps this refresh's reading of every project, and redraws the kanban if its tab is open.</summary>
    private void RefreshKanban(IReadOnlyList<KanbanProjectRead> reads)
    {
        _kanbanReads = reads;
        BuildKanban(force: false);
    }

    // While the tab is closed an empty kanban stands in, so the tab is there to open; with no project there is no tab.
    private void BuildKanban(bool force)
    {
        if (_kanbanReads.Count == 0)
        {
            ShowKanban(null);

            return;
        }

        var watch = Stopwatch.StartNew();
        var sources = _isAllProjectsOpen ? KanbanSources() : [];
        var kanban = KanbanViewModel.Build(sources, _settings,
            key => Board.Card(key) is { } card ? KanbanCardLinks.Of(card) : null,
            project =>
            {
                if (CanOpenFromKanban(project))
                {
                    OpenProject(project);
                }
            },
            (project, piece) =>
            {
                if (CanOpenFromKanban(project))
                {
                    OpenProject(project);
                    ProjectView?.GoToPiece(piece);
                }
            });

        var shown = _allProjectsView as KanbanViewModel;

        if (!force && shown is not null && shown.Signature == kanban.Signature)
        {
            return;
        }

        var built = watch.ElapsedMilliseconds;
        var how = "changed in place";

        // In place, only the cards that changed are drawn again; a new set of rows is drawn whole.
        if (force || shown is null || !_isAllProjectsOpen || shown.Rows.Count == 0 || !shown.TryAdopt(kanban))
        {
            ShowKanban(kanban);
            shown = kanban;
            how = "drawn whole";
        }

        // The spec's measure is refresh to laid out (AC 26): this runs once the redraw has been laid out.
        if (_isAllProjectsOpen)
        {
            var drawn = shown;
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
                TheseusLog.Information("All projects drawn: {Rows} rows, {Cards} cards, {How}; built in {Built} ms, laid out in {Total} ms",
                    drawn.Rows.Count, drawn.Cards.Count(), how, built, watch.ElapsedMilliseconds));
        }
    }

    // Not through AllProjectsView's setter: that wires every project again, and this already runs inside that wiring,
    // which makes the tabs after it.
    private void ShowKanban(KanbanViewModel? kanban)
    {
        if (ReferenceEquals(_allProjectsView, kanban))
        {
            return;
        }

        _allProjectsView = kanban;
        Raise(nameof(AllProjectsView));
        Raise(nameof(IsAllProjectsOpen));

        if (kanban is null && _isAllProjectsOpen)
        {
            Dispatcher.CurrentDispatcher.BeginInvoke(CloseProject);
        }

        CommandManager.InvalidateRequerySuggested();
    }

    // A closed project has no tab to open until it is reopened.
    private bool CanOpenFromKanban(string project)
    {
        if (!IsProjectClosed(project))
        {
            return true;
        }

        Notice = $"{project} is closed: reopen it from Archived on the board.";

        return false;
    }

    private List<KanbanProjectSource> KanbanSources()
    {
        var settings = _settings.Read();
        var colours = ProjectColoursFor([.. _kanbanReads.Select(read => read.Reading.Name)]);

        return [.. _kanbanReads.Select(read =>
        {
            var name = read.Reading.Name;
            var colour = ProjectColours.Of(colours, name);

            if (read.Pieces is not { } pieces || read.Overview is not { } overview)
            {
                return new KanbanProjectSource(name, name, null) { ColourHex = colour, Problem = ProblemOf(read.Reading) };
            }

            var putAway = ProjectClosures.Of(settings, name)?.Word.ToLowerInvariant();
            // A put-away project the kanban does not show needs no view built.
            var view = putAway is null || settings.KanbanShowsClosed ? BuildView(read.Reading, pieces, [], overview, read.Lead, null) : null;

            return new KanbanProjectSource(name, read.Reading.File!.Title, view)
            {
                ColourHex = colour,
                WaitingCount = overview.Waits.Count,
                PutAway = putAway,
            };
        })];
    }
}
