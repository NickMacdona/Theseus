using System.Windows.Input;
using Theseus.Model.Kanban;
using Theseus.Model.Projects;
using Theseus.Model.Settings;

namespace Theseus.App.ViewModels;

/// <summary>
/// The projects kanban, the All projects tab of the project view: a row per
/// project and a column per pipeline stage, each card a piece of work in the column of its current stage. Its cards are
/// the projects' own view boxes; it adds only where each sits and how the board is laid out.
/// </summary>
public sealed class KanbanViewModel : ObservableObject
{
    private readonly ISettingsStore _settings;
    private KanbanLayout _layout;
    private KanbanFilter _filter;

    private KanbanViewModel(ISettingsStore settings, KanbanLayout layout, KanbanFilter filter)
    {
        _settings = settings;
        _layout = layout;
        _filter = filter;
        FoldAllCommand = new Command(_ => SetFolds(true));
        UnfoldAllCommand = new Command(_ => SetFolds(false));
        ResetColumnsCommand = new Command(_ => ResetColumns());
        CollapseAllCardsCommand = new Command(_ => SizeEveryCard(KanbanCardSize.Collapsed));
        ExpandAllCardsCommand = new Command(_ => SizeEveryCard(KanbanCardSize.Expanded));
        ShowAllDetailsCommand = new Command(_ => SizeEveryCard(KanbanCardSize.AllDetails));
        KindFilters = [.. Enum.GetValues<PieceKind>().Select(kind => new KanbanKindFilterViewModel(kind, this))];
    }

    /// <summary>Which cards show, remembered between runs.</summary>
    public KanbanFilter Filter
    {
        get => _filter;
        set
        {
            if (value.RunningOnly == _filter.RunningOnly && value.Kinds.SetEquals(_filter.Kinds))
            {
                return;
            }

            _filter = value;
            _settings.Write(_filter.Into(_settings.Read()));
            ApplyFilter();
        }
    }

    /// <summary>A toggle per kind of card, every kind there is, in the order the kinds are declared.</summary>
    public IReadOnlyList<KanbanKindFilterViewModel> KindFilters { get; }

    /// <summary>Show all: on while nothing is filtered; turning it on clears the filter.</summary>
    public bool ShowsAll
    {
        get => _filter.IsAll;
        set
        {
            if (value)
            {
                Filter = KanbanFilter.All;
            }
            else
            {
                Raise();
            }
        }
    }

    /// <summary>Running only: only the cards a session is working on now.</summary>
    public bool RunningOnly
    {
        get => _filter.RunningOnly;
        set => Filter = _filter.WithRunningOnly(value);
    }

    /// <summary>"Show all (133)".</summary>
    public string ShowAllLabel => $"Show all ({FilterCards.Count})";

    /// <summary>"● Running only (4)": the running cards of the kinds chosen.</summary>
    public string RunningOnlyLabel => $"● Running only ({_filter.RunningCount(FilterCards)})";

    /// <summary>Whether Running only can be pressed: there is a running card, or it is on and must be able to go off.</summary>
    public bool CanRunningOnly => _filter.RunningOnly || _filter.RunningCount(FilterCards) > 0;

    internal IReadOnlyList<(PieceKind Kind, bool Running)> FilterCards { get; private set; } = [];

    /// <summary>A column per stage, in order (AC 8).</summary>
    public IReadOnlyList<KanbanColumnViewModel> Columns { get; private set; } = [];

    /// <summary>A row per project shown (AC 4).</summary>
    public IReadOnlyList<KanbanRowViewModel> Rows { get; private set; } = [];

    /// <summary>Every card, row by row.</summary>
    public IEnumerable<KanbanCardViewModel> Cards => Rows.SelectMany(row => row.Cards);

    /// <summary>Whether closed and archived projects are shown, from View › Show closed projects (AC 4).</summary>
    public bool ShowsClosed { get; private set; }

    /// <summary>Folds every row.</summary>
    public ICommand FoldAllCommand { get; }

    /// <summary>Unfolds every row.</summary>
    public ICommand UnfoldAllCommand { get; }

    /// <summary>View › All projects layout › Reset columns: every column open at its default width, Done collapsed.</summary>
    public ICommand ResetColumnsCommand { get; }

    /// <summary>Cards: Collapsed, and View › Collapse all cards: every card to its title line.</summary>
    public ICommand CollapseAllCardsCommand { get; }

    /// <summary>Cards: Expanded, and View › Expand all cards: every card to its face.</summary>
    public ICommand ExpandAllCardsCommand { get; }

    /// <summary>Cards: All details, and View › Show all details: every card to its face and details.</summary>
    public ICommand ShowAllDetailsCommand { get; }

    /// <summary>Whether every card is collapsed, which presses Cards: Collapsed.</summary>
    public bool AllCollapsed => EveryCardIs(KanbanCardSize.Collapsed);

    /// <summary>Whether every card is expanded, which presses Cards: Expanded.</summary>
    public bool AllExpanded => EveryCardIs(KanbanCardSize.Expanded);

    /// <summary>Whether every card shows its details, which presses Cards: All details.</summary>
    public bool AllShowDetails => EveryCardIs(KanbanCardSize.AllDetails);

    /// <summary>
    /// Builds the kanban.
    /// </summary>
    /// <param name="sources">Every project, in the order of the tabs; put-away ones are left out unless shown.</param>
    /// <param name="settings">Where its layout is kept.</param>
    /// <param name="linksOf">A card's links from its board card, by card key; null gives none.</param>
    /// <param name="openProject">Opens a project's tab, by name.</param>
    /// <param name="openPiece">Opens a project's tab with a piece selected, by project and piece name.</param>
    /// <param name="focusCard">Brings a card's terminal forward, by card key; null offers no Focus on the cards.</param>
    public static KanbanViewModel Build(IReadOnlyList<KanbanProjectSource> sources, ISettingsStore settings,
        Func<string, KanbanCardLinks?> linksOf, Action<string> openProject, Action<string, string> openPiece,
        Action<string>? focusCard = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(linksOf);
        ArgumentNullException.ThrowIfNull(openProject);
        ArgumentNullException.ThrowIfNull(openPiece);

        TheseusSettings stored = settings.Read();
        KanbanViewModel view = new KanbanViewModel(settings, KanbanLayout.From(stored), KanbanFilter.From(stored)) { ShowsClosed = stored.KanbanShowsClosed };
        List<KanbanProjectSource> shown = sources.Where(source => source.PutAway is null || view.ShowsClosed)
            .OrderBy(source => source.PutAway is null ? 0 : 1).ToList();

        Dictionary<KanbanProjectSource, List<KanbanCardViewModel>> cards = shown.ToDictionary(source => source, source => source.View is null
            ? []
            : source.View.AllNodes.Select(box => new KanbanCardViewModel(box, KanbanPlacement.ColumnOf(box.Piece), source.Title,
                linksOf(box.Piece.CardKey) ?? KanbanCardLinks.None, () => openPiece(source.Name, box.Name), focusCard,
                view._layout.SizeOf(source.Name, box.Name), card => view.CardSized(source.Name, box.Name, card.Size))).ToList());

        view.Columns = [.. KanbanColumns.All.Select(column => new KanbanColumnViewModel(column,
            cards.Values.Sum(list => list.Count(card => card.Column == column)), view._layout, view.ColumnChanged))];
        view.Rows = [.. shown.Select(source => new KanbanRowViewModel(source,
            [.. view.Columns.Select(column => new KanbanCellViewModel(column, cards[source].Where(card => card.Column == column.Column)))],
            view._layout.FoldedRows.Contains(source.Name), view.RowChanged, openProject))];
        view.ApplyFilter();

        return view;
    }

    /// <summary>
    /// Takes a new drawing of the same projects in place: every card still there stays, and redraws only if it changed.
    /// False, and nothing changed, when the rows differ: the shell then shows the new drawing instead.
    /// </summary>
    public bool TryUpdate(KanbanViewModel next)
    {
        ArgumentNullException.ThrowIfNull(next);

        if (next.ShowsClosed != ShowsClosed
            || !Rows.Select(row => row.Name).SequenceEqual(next.Rows.Select(row => row.Name), StringComparer.Ordinal))
        {
            return false;
        }

        for (int index = 0; index < Rows.Count; index++)
        {
            Rows[index].Update(next.Rows[index]);
        }

        ApplyFilter();

        return true;
    }

    /// <summary>Fits every open column to its widest card (Ctrl+Plus, AC 13), given each column's widest as measured.</summary>
    public void FitAll(Func<KanbanColumnViewModel, double> widestOf)
    {
        ArgumentNullException.ThrowIfNull(widestOf);

        foreach (KanbanColumnViewModel? column in Columns.Where(column => column.IsOpen))
        {
            column.Fit(widestOf(column));
        }
    }

    /// <summary>Shows or hides closed and archived projects; the shell rebuilds the kanban after it.</summary>
    public void SetShowsClosed(bool shows)
    {
        ShowsClosed = shows;
        _settings.Write(_settings.Read() with { KanbanShowsClosed = shows });
        Raise(nameof(ShowsClosed));
    }

    private void ApplyFilter()
    {
        FilterCards = [.. Cards.Select(card => (card.Kind, card.IsRunning))];

        foreach (KanbanCardViewModel card in Cards)
        {
            card.IsShown = _filter.Shows(card.Kind, card.IsRunning);
        }

        foreach (KanbanColumnViewModel column in Columns)
        {
            List<KanbanCardViewModel> cards = Cards.Where(card => card.Column == column.Column).ToList();
            column.SetCounts(cards.Count, cards.Count(card => card.IsShown), !_filter.IsAll);
        }

        foreach (KanbanRowViewModel row in Rows)
        {
            row.Refiltered(!_filter.IsAll);
        }

        foreach (KanbanKindFilterViewModel kind in KindFilters)
        {
            kind.Refresh();
        }

        Raise(nameof(Filter));
        Raise(nameof(ShowsAll));
        Raise(nameof(RunningOnly));
        Raise(nameof(ShowAllLabel));
        Raise(nameof(RunningOnlyLabel));
        Raise(nameof(CanRunningOnly));
    }

    private void SetFolds(bool folded)
    {
        foreach (KanbanRowViewModel row in Rows)
        {
            row.IsFolded = folded;
        }
    }

    private void ResetColumns()
    {
        _layout = _layout.WithColumnsReset();
        Save();

        foreach (KanbanColumnViewModel column in Columns)
        {
            column.Take(_layout);
        }
    }

    private void ColumnChanged(KanbanColumnViewModel column)
    {
        _layout = _layout.WithCollapsed(column.Column, column.IsCollapsed).WithWidth(column.Column, column.OpenWidth);
        Save();
    }

    private void RowChanged(KanbanRowViewModel row)
    {
        _layout = _layout.WithFolded(row.Name, row.IsFolded);
        Save();
    }

    private bool EveryCardIs(KanbanCardSize size) => Cards.Any() && Cards.All(card => card.Size == size);

    private void SizeEveryCard(KanbanCardSize size)
    {
        foreach (KanbanRowViewModel row in Rows)
        {
            foreach (KanbanCardViewModel card in row.Cards)
            {
                card.Take(size);
                _layout = _layout.WithCardSize(row.Name, card.Box.Name, size);
            }
        }

        Save();
        RaiseCardSizes();
    }

    private void CardSized(string project, string piece, KanbanCardSize size)
    {
        _layout = _layout.WithCardSize(project, piece, size);
        Save();
        RaiseCardSizes();
    }

    private void RaiseCardSizes()
    {
        Raise(nameof(AllCollapsed));
        Raise(nameof(AllExpanded));
        Raise(nameof(AllShowDetails));
    }

    private void Save() => _settings.Write(_layout.Into(_settings.Read()));
}
