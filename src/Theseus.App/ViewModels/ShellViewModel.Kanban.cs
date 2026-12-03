using System.Diagnostics;
using System.Windows.Threading;
using Theseus.Model.Board;
using Theseus.Model.Diagnostics;
using Theseus.Model.Projects;
using Theseus.Model.Settings;

namespace Theseus.App.ViewModels;

/// <summary>
/// The projects kanban in the All projects tab (projects-kanban spec AC 1 to 4, 21). Each refresh keeps what it read of
/// every project; the kanban is built from that only while the tab is open, from one project view per project that is
/// updated in place, and its cards are updated in place too.
/// </summary>
public sealed partial class ShellViewModel
{
    private IReadOnlyList<KanbanProjectRead> _kanbanReads = [];
    private Dictionary<string, ProjectViewModel> _kanbanViews = new Dictionary<string, ProjectViewModel>(StringComparer.OrdinalIgnoreCase);
    private Command? _kanbanShowsClosed;
    private Command? _kanbanFoldAll;
    private Command? _kanbanUnfoldAll;

    /// <summary>View › Show closed projects: closed and archived projects get rows of their own on All projects.</summary>
    public Command KanbanShowsClosedCommand => _kanbanShowsClosed ??= _commands.Track(new Command(_ =>
        {
            if (AllProjectsView is { } kanban)
            {
                kanban.SetShowsClosed(!kanban.ShowsClosed);
                Raise(nameof(KanbanShowsClosed));
                BuildKanban(force: true);
            }
        }, _ => IsAllProjectsOpen, this));

    /// <summary>Whether All projects shows closed and archived projects, for the menu item's tick.</summary>
    public bool KanbanShowsClosed => _settings.Read().KanbanShowsClosed;

    /// <summary>View › Fold all rows, on All projects.</summary>
    public Command KanbanFoldAllCommand => _kanbanFoldAll ??= _commands.Track(new Command(
        _ => AllProjectsView?.FoldAllCommand.Execute(null), _ => IsAllProjectsOpen, this));

    /// <summary>View › Unfold all rows, on All projects.</summary>
    public Command KanbanUnfoldAllCommand => _kanbanUnfoldAll ??= _commands.Track(new Command(
        _ => AllProjectsView?.UnfoldAllCommand.Execute(null), _ => IsAllProjectsOpen, this));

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

        Stopwatch watch = Stopwatch.StartNew();
        List<KanbanProjectSource> sources = _isAllProjectsOpen ? KanbanSources() : [];
        KanbanViewModel kanban = KanbanViewModel.Build(sources, _settings,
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

        KanbanViewModel? shown = _allProjectsView;
        long built = watch.ElapsedMilliseconds;
        string how = "changed in place";

        // In place, only the cards that changed are drawn again; a new set of rows is drawn whole.
        if (force || shown is null || !_isAllProjectsOpen || shown.Rows.Count == 0 || !shown.TryUpdate(kanban))
        {
            ShowKanban(kanban);
            shown = kanban;
            how = "drawn whole";
        }

        // The spec's measure is refresh to laid out (AC 26): this runs once the redraw has been laid out.
        if (_isAllProjectsOpen)
        {
            KanbanViewModel drawn = shown;
            _dispatcher.PostAfterLayout(() =>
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
            _dispatcher.Post(CloseProject);
        }

        _commands.RaiseAll();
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
        TheseusSettings settings = _settings.Read();
        IReadOnlyDictionary<string, string> colours = ProjectColoursFor([.. _kanbanReads.Select(read => read.Reading.Name)]);
        Dictionary<string, ProjectViewModel> views = new Dictionary<string, ProjectViewModel>(StringComparer.OrdinalIgnoreCase);

        List<KanbanProjectSource> sources = [.. _kanbanReads.Select(read =>
        {
            string name = read.Reading.Name;
            string? colour = ProjectColours.Of(colours, name);

            if (read.Pieces is not { } pieces || read.Overview is not { } overview)
            {
                return new KanbanProjectSource(name, name, null) { ColourHex = colour, Problem = ProblemOf(read.Reading) };
            }

            string? putAway = ProjectClosures.Of(settings, name)?.Word.ToLowerInvariant();
            // A put-away project the kanban does not show needs no view built.
            ProjectViewModel? view = putAway is null || settings.KanbanShowsClosed
                ? BuildView(read.Reading, pieces, [], overview, read.Lead, _kanbanViews.GetValueOrDefault(name))
                : null;

            if (view is not null)
            {
                views[name] = view;
            }

            return new KanbanProjectSource(name, read.Reading.File!.Title, view)
            {
                ColourHex = colour,
                WaitingCount = overview.Waits.Count,
                PutAway = putAway,
            };
        })];
        _kanbanViews = views;

        return sources;
    }
}
