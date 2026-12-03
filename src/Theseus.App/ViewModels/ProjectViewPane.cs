using Theseus.Model.Settings;

namespace Theseus.App.ViewModels;

/// <summary>
/// The Properties pane of a project view: docked beside the flow while the window is wide enough, an overlay over it
/// while not, and as wide as the owner last left it.
/// </summary>
internal sealed class ProjectViewPane
{
    private readonly ProjectViewModel _view;
    private readonly ISettingsStore _settings;

    public ProjectViewPane(ProjectViewModel view, ISettingsStore settings, bool isDocked)
    {
        _view = view;
        _settings = settings;
        IsDocked = isDocked;
        Width = settings.Read().PaneSizes.TryGetValue(ProjectPaneWidth.SettingsKey, out double width) ? width : ProjectPaneWidth.Default;
    }

    public bool IsDocked { get; private set; }

    public bool IsOverlayOpen { get; private set; }

    public double Width { get; private set; }

    /// <summary>
    /// Whether the view is wide enough for the pane beside the flow. On the change to too narrow the status bar says so
    /// once; on the change back the overlay closes and the pane docks.
    /// </summary>
    public void Fits(bool fits, Action<string>? notice)
    {
        if (fits == IsDocked)
        {
            return;
        }

        IsDocked = fits;

        if (fits)
        {
            SetOverlay(false);
        }
        else
        {
            notice?.Invoke(ProjectViewModel.PaneHiddenNotice);
        }

        _view.RaiseEach(nameof(_view.IsPaneDocked));
    }

    public void SetOverlay(bool open)
    {
        if (IsOverlayOpen != open)
        {
            IsOverlayOpen = open;
            _view.RaiseEach(nameof(_view.IsOverlayOpen));
        }
    }

    public void RememberWidth(double width)
    {
        Width = width;

        TheseusSettings settings = _settings.Read();
        _settings.Write(settings with { PaneSizes = new Dictionary<string, double>(settings.PaneSizes) { [ProjectPaneWidth.SettingsKey] = width } });
    }
}
