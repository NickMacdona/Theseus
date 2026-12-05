using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Theseus.App.ViewModels;

namespace Theseus.App.Views;

/// <summary>
/// The projects kanban's view (projects-kanban spec AC 11 to 15, 23). It holds the headers still against the body's
/// scrolling, turns edge drags and double-clicks into the column's resize and fit, measures cards for a fit, and moves
/// focus between cards with the arrow keys. What anything means is the view model's.
/// </summary>
public partial class KanbanView : UserControl
{
    /// <summary>Ctrl+Plus: fits every open column to its cards, Explorer's key for the same.</summary>
    public static RoutedUICommand FitAll { get; } = new("Fit every column", nameof(FitAll), typeof(KanbanView));

    /// <summary>How far Ctrl+Left and Ctrl+Right resize a focused column (AC 23).</summary>
    public const double KeyResizeStep = 16;

    /// <summary>How wide the row headers are, drawn over the left of the scrolling cells.</summary>
    public const double RowHeaderWidth = 220;

    /// <summary>Creates the view.</summary>
    public KanbanView()
    {
        InitializeComponent();
        DataContextChanged += OnKanbanReplaced;
        LayoutUpdated += OnLayoutUpdated;
    }

    // How far beyond the view a card is drawn in full, so a short scroll finds it drawn.
    private const double RealiseMargin = 400;

    /// <summary>
    /// Moves every row header right by the body's horizontal offset, so the headers stay at the left while the cells
    /// scroll under them (AC 5, 15). One transform, shared by every header.
    /// </summary>
    public TranslateTransform RowHeaderShift { get; } = new();

    private KanbanViewModel? Kanban => DataContext as KanbanViewModel;

    // The shell replaces the kanban when what it draws changed and the same view draws the new one, keeping its scroll;
    // the regenerated rows would drop keyboard focus, so it goes back to the same piece of work (AC 21).
    private void OnKanbanReplaced(object sender, DependencyPropertyChangedEventArgs e)
    {
        (string, string)? focused = Keyboard.FocusedElement is Border { DataContext: KanbanCardViewModel card } frame && IsAncestorOf(frame)
            ? (card.ProjectTitle, card.Box.Name)
            : default((string, string)?);

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (focused is { } was && Descendants<Border>(RowList).FirstOrDefault(border => Equals(border.Tag, "Card")
                    && border.DataContext is KanbanCardViewModel each && each.ProjectTitle == was.Item1 && each.Box.Name == was.Item2) is { } again)
            {
                again.Focus();
            }
        });
    }

    // Every card stands as a plain frame until it comes within RealiseMargin of the view, then is drawn in full (AC 26).
    // This runs after each layout pass; drawing a card makes another, which WPF runs before it renders or returns.
    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (Kanban is null || Body.ViewportHeight <= 0)
        {
            return;
        }

        Rect near = new Rect(-RealiseMargin, -RealiseMargin, Body.ViewportWidth + (2 * RealiseMargin), Body.ViewportHeight + (2 * RealiseMargin));

        foreach (Border? frame in Descendants<Border>(RowList).Where(border => border.Tag is "Placeholder" or "RowPlaceholder").ToList())
        {
            if (!frame.IsArrangeValid || frame.ActualHeight == 0
                || !near.IntersectsWith(frame.TransformToAncestor(Body).TransformBounds(new Rect(frame.RenderSize))))
            {
                continue;
            }

            switch (frame.DataContext)
            {
                case KanbanCardViewModel card:
                    card.IsRealised = true;
                    break;
                case KanbanRowViewModel row:
                    row.IsRealised = true;
                    break;
            }
        }
    }

    // Tab can reach a card not yet drawn; it is drawn, and the drawn card takes the focus.
    private void OnPlaceholderFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is Border { DataContext: KanbanCardViewModel card })
        {
            FocusCard(card);
        }
    }

    private bool FocusCard(KanbanCardViewModel card)
    {
        if (Kanban?.Rows.FirstOrDefault(row => row.Cards.Contains(card)) is { } row)
        {
            row.IsRealised = true;
        }

        card.IsRealised = true;
        UpdateLayout();

        if (Descendants<Border>(RowList).FirstOrDefault(border => Equals(border.Tag, "Card") && border.DataContext == card) is not { } frame)
        {
            return false;
        }

        frame.Focus();

        return true;
    }

    private void OnBodyScrolled(object sender, ScrollChangedEventArgs e)
    {
        RowHeaderShift.X = Body.HorizontalOffset;
        HeaderShift.X = -Body.HorizontalOffset;
    }

    // Shift and the wheel scroll sideways, as Windows lists do (AC 15).
    private void OnBodyWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            Body.ScrollToHorizontalOffset(Body.HorizontalOffset - e.Delta);
            e.Handled = true;
        }
    }

    private void OnEdgeDrag(object sender, DragDeltaEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is KanbanColumnViewModel column)
        {
            column.Drag(column.OpenWidth + e.HorizontalChange);
        }
    }

    private void OnEdgeDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is KanbanColumnViewModel column)
        {
            column.EndDrag();
        }
    }

    private void OnEdgeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is KanbanColumnViewModel column)
        {
            column.Fit(WidestCard(column));
            e.Handled = true;
        }
    }

    private void OnFitAll(object sender, ExecutedRoutedEventArgs e) => Kanban?.FitAll(WidestCard);

    /// <summary>
    /// The widest of a column's cards at their natural width, with the cell's padding: what double-clicking its edge
    /// fits it to (AC 13). Zero when it holds no card drawn.
    /// </summary>
    internal double WidestCard(KanbanColumnViewModel column)
    {
        double widest = 0.0;

        foreach (Border? card in Descendants<Border>(RowList).Where(border => Equals(border.Tag, "Card")
                     && border.DataContext is KanbanCardViewModel each && each.Column == column.Column))
        {
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            widest = Math.Max(widest, card.DesiredSize.Width);
            card.InvalidateMeasure();
        }

        // The cell's padding (8 each side) and its 1 px border.
        return widest > 0 ? widest + 17 : 0;
    }

    private void OnColumnKeyDown(object sender, KeyEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not KanbanColumnViewModel column || !Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            return;
        }

        if (e.Key == Key.Left)
        {
            column.ResizeBy(-KeyResizeStep);
            e.Handled = true;
        }
        else if (e.Key == Key.Right)
        {
            column.ResizeBy(KeyResizeStep);
            e.Handled = true;
        }
    }

    private void OnCardMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { DataContext: KanbanCardViewModel card } frame)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            card.OpenCommand.Execute(null);
            e.Handled = true;
        }
        else
        {
            frame.Focus();
        }
    }

    // The menu is made when it is asked for, by right-click, Shift+F10 or the menu key, not once per card drawn: a
    // hundred cards each carrying a built menu was most of the kanban's layout time.
    private void OnCardMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not Border { DataContext: KanbanCardViewModel card } frame)
        {
            return;
        }

        e.Handled = true;

        ContextMenu menu = new ContextMenu
        {
            ItemsSource = card.MenuEntries,
            ItemContainerStyle = (Style)FindResource("KanbanMenuItem"),
            PlacementTarget = frame,
            Placement = e.CursorLeft < 0 ? PlacementMode.Bottom : PlacementMode.MousePoint,
        };

        menu.IsOpen = true;
    }

    // Left and Right go to the neighbouring cell's first card in the row, Up and Down within the cell (AC 23).
    private void OnCardKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not Border { DataContext: KanbanCardViewModel card } || Keyboard.Modifiers != ModifierKeys.None
            || Kanban?.Rows.FirstOrDefault(row => row.Cards.Contains(card)) is not { } row)
        {
            return;
        }

        KanbanCellViewModel cell = row.Cells.First(each => each.Cards.Contains(card));
        List<KanbanCardViewModel> shown = cell.Cards.Where(each => each.IsShown).ToList();
        int at = shown.IndexOf(card);
        int cellAt = row.Cells.ToList().IndexOf(cell);

        KanbanCardViewModel? target = e.Key switch
        {
            Key.Down => shown.ElementAtOrDefault(at + 1),
            Key.Up => at > 0 ? shown[at - 1] : null,
            Key.Right => row.Cells.Skip(cellAt + 1).FirstOrDefault(each => each.Column.IsOpen && each.Shown > 0)?.Cards.First(each => each.IsShown),
            Key.Left => row.Cells.Take(cellAt).LastOrDefault(each => each.Column.IsOpen && each.Shown > 0)?.Cards.First(each => each.IsShown),
            _ => null,
        };

        if (target is not null && FocusCard(target))
        {
            e.Handled = true;
        }
    }

    // The body's scrolling thinks its left edge is clear, but the row headers are drawn over it, so a card focused by
    // the keyboard is scrolled out from under them as well as into view.
    private void OnCardFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not FrameworkElement frame || !ReferenceEquals(e.NewFocus, frame))
        {
            return;
        }

        frame.BringIntoView();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            double left = frame.TranslatePoint(new Point(0, 0), Body).X;

            if (left < RowHeaderWidth)
            {
                Body.ScrollToHorizontalOffset(Body.HorizontalOffset - (RowHeaderWidth - left));
            }
        });
    }

    // One row opens it; several open a menu of them (AC 17).
    private void OnLinkClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: IReadOnlyList<CardItemRow> rows } button || rows.Count == 0)
        {
            return;
        }

        if (rows.Count == 1)
        {
            rows[0].OpenCommand.Execute(null);

            return;
        }

        ContextMenu menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };

        foreach (CardItemRow row in rows)
        {
            menu.Items.Add(new MenuItem { Header = row.Display, Command = row.OpenCommand, ToolTip = row.Tooltip });
        }

        menu.IsOpen = true;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T each in Descendants<T>(child))
            {
                yield return each;
            }
        }
    }
}
