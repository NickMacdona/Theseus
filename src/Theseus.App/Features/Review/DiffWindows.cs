using System.Windows;
using Theseus.Core.Domain;

namespace Theseus.App.Features.Review;

/// <summary>The "Review changes" windows that are open, one per card, so a refresh can bring each its card's threads.</summary>
internal sealed class DiffWindows(Func<Workstream, DiffReviewViewModel> create)
{
    private readonly Lock _gate = new();
    private readonly List<DiffReviewViewModel> _open = [];
    private readonly Dictionary<string, DiffReviewWindow> _windows = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The view models of the open windows. Safe from any thread.</summary>
    public IReadOnlyList<DiffReviewViewModel> Open
    {
        get
        {
            lock (_gate)
            {
                return [.. _open];
            }
        }
    }

    /// <summary>Has refreshes reach a view model until what is returned is disposed.</summary>
    public IDisposable Track(DiffReviewViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        lock (_gate)
        {
            _open.Add(viewModel);
        }

        return new Untrack(this, viewModel);
    }

    /// <summary>Opens the card's window, or brings the one already open to the front. Call on the UI thread.</summary>
    public void Show(Workstream card)
    {
        ArgumentNullException.ThrowIfNull(card);

        if (_windows.TryGetValue(card.Key, out DiffReviewWindow? open))
        {
            open.Activate();

            return;
        }

        DiffReviewViewModel viewModel = create(card);
        DiffReviewWindow window = new() { Owner = Application.Current?.MainWindow, DataContext = viewModel };
        IDisposable tracked = Track(viewModel);

        _windows[card.Key] = window;
        window.Closed += (_, _) =>
        {
            tracked.Dispose();
            _windows.Remove(card.Key);
        };
        window.Show();
        _ = viewModel.LoadAsync(CancellationToken.None);
    }

    private sealed class Untrack(DiffWindows windows, DiffReviewViewModel viewModel) : IDisposable
    {
        public void Dispose()
        {
            lock (windows._gate)
            {
                windows._open.Remove(viewModel);
            }
        }
    }
}
