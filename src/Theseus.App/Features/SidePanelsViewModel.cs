using Theseus.App.ViewModels;
using Theseus.Core.Features;

namespace Theseus.App.Features;

/// <summary>The registered side panels, in order, and the one showing.</summary>
public sealed class SidePanelsViewModel : ObservableObject
{
    private PanelRegistration? _selected;

    public SidePanelsViewModel(IReadOnlyList<PanelRegistration> panels)
    {
        Panels = [.. panels.OrderBy(panel => panel.Order)];
        _selected = Panels.Count > 0 ? Panels[0] : null;
        ShowNarrowCommand = new RelayCommand(_ => Selected = Panels.FirstOrDefault(panel => !panel.Wide) ?? Selected);
    }

    /// <summary>Whether the panel showing is one drawn over the board.</summary>
    public bool ShowsWide => _selected?.Wide == true;

    /// <summary>Leaves a wide panel for the first panel that fits the side area.</summary>
    public RelayCommand ShowNarrowCommand { get; }

    public IReadOnlyList<PanelRegistration> Panels { get; }

    /// <summary>The tab strip is only worth its height when there is a choice to make.</summary>
    public bool HasTabs => Panels.Count > 1;

    public PanelRegistration? Selected
    {
        get => _selected;
        set
        {
            // A list box clears its selection while it rebuilds; the panel area must never go blank for that.
            if (value is not null && Set(ref _selected, value))
            {
                Raise(nameof(ShowsWide));
            }
        }
    }
}
