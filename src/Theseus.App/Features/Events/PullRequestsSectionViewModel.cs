using Theseus.App.ViewModels;
using Theseus.Core.Events;

namespace Theseus.App.Features.Events;

/// <summary>The drawer section listing the watched pull requests of whichever card the drawer shows.</summary>
public sealed class PullRequestsSectionViewModel : ObservableObject
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<PullRequestDetail>> Nothing =
        new Dictionary<string, IReadOnlyList<PullRequestDetail>>();

    private readonly DetailDrawerViewModel _drawer;
    private IReadOnlyDictionary<string, IReadOnlyList<PullRequestDetail>> _byCard = Nothing;
    private IReadOnlyList<PullRequestDetail> _items = [];

    public PullRequestsSectionViewModel(DetailDrawerViewModel drawer)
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

    public IReadOnlyList<PullRequestDetail> Items => _items;

    public string Empty => _items.Count == 0 ? "This card watches no pull requests." : string.Empty;

    /// <summary>Takes what every card watches, by card key. Call on the UI thread.</summary>
    public void Show(IReadOnlyDictionary<string, IReadOnlyList<PullRequestDetail>> byCard)
    {
        ArgumentNullException.ThrowIfNull(byCard);

        _byCard = byCard;
        Sync();
    }

    private void Sync()
    {
        IReadOnlyList<PullRequestDetail> wanted =
            _byCard.TryGetValue(_drawer.Key, out IReadOnlyList<PullRequestDetail>? found) ? found : [];

        if (_items.SequenceEqual(wanted))
        {
            return;
        }

        _items = wanted;
        Raise(nameof(Items));
        Raise(nameof(Empty));
    }
}
