using Theseus.App.ViewModels;

namespace Theseus.App.Features.Liveness;

/// <summary>The drawer's Activity section: what the session of the card on show is doing, and its sub-agents.</summary>
internal sealed class ActivitySectionViewModel : ObservableObject
{
    private static readonly IReadOnlyDictionary<string, ActivityDetail> Nothing = new Dictionary<string, ActivityDetail>();

    private readonly DetailDrawerViewModel _drawer;
    private IReadOnlyDictionary<string, ActivityDetail> _byCard = Nothing;
    private ActivityDetail? _shown;

    public ActivitySectionViewModel(DetailDrawerViewModel drawer)
    {
        ArgumentNullException.ThrowIfNull(drawer);

        _drawer = drawer;

        drawer.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName == nameof(DetailDrawerViewModel.Key))
            {
                Sync();
            }
        };
    }

    public string Empty => _shown is null ? "This card has no live session." : string.Empty;

    public string Summary => _shown?.Summary ?? string.Empty;

    public string Tool => _shown?.Tool ?? string.Empty;

    public IReadOnlyList<ActivityAgentRow> Agents => _shown?.Agents ?? [];

    public string AgentsHeading => _shown is null ? string.Empty
        : _shown.Agents.Count == 0 ? "No running or recently finished sub-agents."
        : "Sub-agents";

    /// <summary>Takes what every card with a live session is doing, by card key. Call on the UI thread.</summary>
    public void Show(IReadOnlyDictionary<string, ActivityDetail> byCard)
    {
        ArgumentNullException.ThrowIfNull(byCard);

        _byCard = byCard;
        Sync();
    }

    private void Sync()
    {
        ActivityDetail? wanted = _byCard.GetValueOrDefault(_drawer.Key ?? string.Empty);

        if (Equals(_shown, wanted))
        {
            return;
        }

        _shown = wanted;
        Raise(nameof(Empty));
        Raise(nameof(Summary));
        Raise(nameof(Tool));
        Raise(nameof(Agents));
        Raise(nameof(AgentsHeading));
    }
}
