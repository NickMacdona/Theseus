using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Theseus.App.Features.Review;

/// <summary>The review of one card's changes: its changed files, one file's diff, and its board threads. A window of its own, not a dialog.</summary>
public partial class DiffReviewWindow : Window
{
    private DiffReviewViewModel? _viewModel;

    public DiffReviewWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as DiffReviewViewModel);
        SourceInitialized += (_, _) =>
        {
            Width = Math.Min(Width, SystemParameters.WorkArea.Width - 40);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height - 40);
        };
        Closed += (_, _) => Attach(null);
    }

    private void Attach(DiffReviewViewModel? viewModel)
    {
        if (_viewModel is not null)
        {
            _viewModel.RevealRequested -= Reveal;
        }

        _viewModel = viewModel;

        if (_viewModel is not null)
        {
            _viewModel.RevealRequested += Reveal;
        }
    }

    private void OnLinesSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.Selection = [.. Lines.SelectedItems.OfType<DiffLineRow>()];
        }
    }

    // Asked for from wherever the view model finished its work; the list is touched on its own thread, once the row is among its items.
    private void Reveal(object row) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            Lines.ScrollIntoView(row);

            if (row is DiffCommentBoxRow)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
                {
                    if (Lines.ItemContainerGenerator.ContainerFromItem(row) is ListBoxItem container)
                    {
                        container.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First));
                    }
                });
            }
        });
}
