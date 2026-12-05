using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Theseus.App.Services;
using Theseus.Model.Copying;

namespace Theseus.App.Controls.Selection;

/// <summary>
/// The selection in one pane, as in a document: a drag from one letter to another across every line the pane shows,
/// Select all and Copy. Buttons, links and boxes a person types in keep their presses; a drag never presses anything.
/// </summary>
public sealed class PaneSelection
{
    private readonly FrameworkElement _pane;
    private List<TextPiece> _lines = [];
    private List<Rect> _bounds = [];
    private TextSpot _anchor;
    private TextSpot _end;
    private FrameworkElement? _anchorElement;
    private FrameworkElement? _endElement;
    private Point _pressedAt;
    private bool _pressed;
    private bool _dragging;
    private SelectionHighlight? _highlight;
    private ScrollViewer? _scroller;

    internal PaneSelection(FrameworkElement pane)
    {
        _pane = pane;
        pane.Focusable = true;
        pane.FocusVisualStyle = null;
        KeyboardNavigation.SetIsTabStop(pane, false);
        pane.PreviewMouseLeftButtonDown += OnPress;
        pane.PreviewMouseMove += OnMove;
        pane.PreviewMouseLeftButtonUp += OnRelease;
        pane.LostMouseCapture += (_, _) => _dragging = false;
        pane.PreviewKeyDown += OnKey;
        pane.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, e) => { Copy(); e.Handled = true; }, (_, e) => { e.CanExecute = HasSelection; e.Handled = true; }));
        pane.CommandBindings.Add(new CommandBinding(ApplicationCommands.SelectAll, (_, e) => { SelectAll(); e.Handled = true; }, (_, e) => { e.CanExecute = true; e.Handled = true; }));
        pane.Loaded += (_, _) => WatchScrolling();
        pane.LayoutUpdated += (_, _) => FollowLayout();
    }

    /// <summary>Whether any text is selected.</summary>
    public bool HasSelection => _anchor.CompareTo(_end) != 0;

    /// <summary>Selects every line the pane shows.</summary>
    public void SelectAll()
    {
        Refresh();

        if (_lines.Count == 0)
        {
            return;
        }

        Set(new TextSpot(0, 0), new TextSpot(_lines.Count - 1, _lines[^1].Text.Length));
    }

    /// <summary>Selects from the letter nearest one point to the letter nearest another, both in the pane's own units.</summary>
    public void SelectBetween(Point from, Point to)
    {
        Refresh();
        Set(SpotAt(from), SpotAt(to));
    }

    /// <summary>Clears the selection.</summary>
    public void Clear() => Set(default, default);

    /// <summary>The selection as plain text, in reading order.</summary>
    public string SelectedText() => PlainTextLayout.Compose([.. Parts().Select(part => part.Line.Placed(_pane, part.Start, part.End))]);

    /// <summary>Puts the selection on the clipboard, and tells a screen reader how many lines went.</summary>
    public void Copy()
    {
        if (!HasSelection)
        {
            return;
        }

        string text = SelectedText();

        if (ClipboardText.TryCopy(text))
        {
            int lines = PlainTextLayout.LineCount(text);
            UIElementAutomationPeer.CreatePeerForElement(_pane)?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted,
                AutomationNotificationProcessing.ImportantMostRecent, lines == 1 ? "Copied, 1 line" : $"Copied, {lines} lines", "TextCopied");
        }
    }

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        DependencyObject? source = e.OriginalSource as DependencyObject;

        if (IsAControl(source))
        {
            return;
        }

        _pane.Focus();
        _pressed = true;
        _pressedAt = e.GetPosition(_pane);
        Refresh();
        TextSpot at = SpotAt(_pressedAt);

        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && HasSelection)
        {
            Set(_anchor, at);
            e.Handled = true;

            return;
        }

        Set(at, at);

        // A read-only box would start a selection of its own, inside itself alone.
        if (Above<TextBox>(source) is { IsReadOnly: true })
        {
            e.Handled = true;
        }
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (!_pressed || e.LeftButton != MouseButtonState.Pressed)
        {
            _pressed = false;

            return;
        }

        Point at = e.GetPosition(_pane);

        if (!_dragging)
        {
            if (Math.Abs(at.X - _pressedAt.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(at.Y - _pressedAt.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            if (Mouse.Captured is not null && !ReferenceEquals(Mouse.Captured, _pane))
            {
                _pressed = false;

                return;
            }

            _dragging = _pane.CaptureMouse();
        }

        Set(_anchor, SpotAt(at));
    }

    private void OnRelease(object sender, MouseButtonEventArgs e)
    {
        _pressed = false;

        if (_dragging)
        {
            _dragging = false;
            _pane.ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && HasSelection)
        {
            Clear();
            e.Handled = true;
        }
    }

    private void Refresh()
    {
        _lines = TextPieceWalker.Walk(_pane);
        _bounds = [.. _lines.Select(line => line.BoundsIn(_pane))];
    }

    private void Set(TextSpot anchor, TextSpot end)
    {
        _anchor = anchor;
        _end = end;
        _anchorElement = ElementOf(anchor);
        _endElement = ElementOf(end);
        Draw();
    }

    private FrameworkElement? ElementOf(TextSpot spot) => spot.Line < _lines.Count ? _lines[spot.Line].Element : null;

    // The pane's text moves when it is laid out again: a refresh of the board, a fold, a resize. The selection follows its
    // two ends while both are still shown, and clears once either goes.
    private void FollowLayout()
    {
        if (!HasSelection || _dragging)
        {
            return;
        }

        if (_anchorElement is null || _endElement is null || !_anchorElement.IsVisible || !_endElement.IsVisible
            || !_anchorElement.IsDescendantOf(_pane) || !_endElement.IsDescendantOf(_pane))
        {
            Clear();

            return;
        }

        List<Rect> before = _bounds;
        Refresh();
        int anchorLine = _lines.FindIndex(line => ReferenceEquals(line.Element, _anchorElement));
        int endLine = _lines.FindIndex(line => ReferenceEquals(line.Element, _endElement));

        if (anchorLine < 0 || endLine < 0)
        {
            Clear();

            return;
        }

        TextSpot anchor = new(anchorLine, Math.Min(_anchor.Index, _lines[anchorLine].Text.Length));
        TextSpot end = new(endLine, Math.Min(_end.Index, _lines[endLine].Text.Length));

        if (anchor != _anchor || end != _end || !before.SequenceEqual(_bounds))
        {
            Set(anchor, end);
        }
    }

    private IEnumerable<(int Index, TextPiece Line, int Start, int End)> Parts()
    {
        if (!HasSelection)
        {
            yield break;
        }

        TextSpot from = TextSpot.Earlier(_anchor, _end);
        TextSpot to = TextSpot.Later(_anchor, _end);

        for (int line = from.Line; line <= to.Line && line < _lines.Count; line++)
        {
            int start = line == from.Line ? from.Index : 0;
            int end = line == to.Line ? Math.Min(to.Index, _lines[line].Text.Length) : _lines[line].Text.Length;

            if (end > start)
            {
                yield return (line, _lines[line], start, end);
            }
        }
    }

    // The nearest line to a point, nearer down the page counting far more than nearer across, then its nearest letter.
    private TextSpot SpotAt(Point inPane)
    {
        if (_lines.Count == 0)
        {
            return default;
        }

        int nearest = 0;
        double distance = double.MaxValue;

        for (int line = 0; line < _bounds.Count; line++)
        {
            Rect box = _bounds[line];
            double across = inPane.X < box.Left ? box.Left - inPane.X : Math.Max(0, inPane.X - box.Right);
            double down = inPane.Y < box.Top ? box.Top - inPane.Y : Math.Max(0, inPane.Y - box.Bottom);
            double weighed = (down * 1000) + across;

            if (weighed < distance)
            {
                distance = weighed;
                nearest = line;
            }
        }

        TextPiece piece = _lines[nearest];
        Point inLine = _pane.TransformToDescendant(piece.Element).Transform(inPane);

        return new TextSpot(nearest, Math.Clamp(piece.IndexAt(inLine), 0, piece.Text.Length));
    }

    private void Draw()
    {
        if (_highlight is null)
        {
            if (!HasSelection || AdornerLayer.GetAdornerLayer(_pane) is not { } layer)
            {
                return;
            }

            _highlight = new SelectionHighlight(_pane);
            layer.Add(_highlight);
        }

        Rect shown = Shown();
        _highlight.Show([.. Parts().Where(part => _bounds[part.Index].IntersectsWith(shown))
            .SelectMany(part => part.Line.DrawnIn(_pane, part.Start, part.End))]);
    }

    // Only what is on screen is drawn, so a selection of the whole of a long pane costs what one screenful does.
    private Rect Shown()
    {
        if (_scroller is null || !_pane.IsDescendantOf(_scroller))
        {
            return new Rect(_pane.RenderSize);
        }

        return _scroller.TransformToDescendant(_pane).TransformBounds(new Rect(0, 0, _scroller.ViewportWidth, _scroller.ViewportHeight));
    }

    private void WatchScrolling()
    {
        _scroller = Above<ScrollViewer>(VisualTreeHelper.GetParent(_pane));

        if (_scroller is not null)
        {
            _scroller.ScrollChanged -= OnScrolled;
            _scroller.ScrollChanged += OnScrolled;
        }
    }

    private void OnScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (HasSelection)
        {
            Draw();
        }
    }

    private bool IsAControl(DependencyObject? source)
    {
        for (DependencyObject? at = source; at is not null && !ReferenceEquals(at, _pane); at = Parent(at))
        {
            if (at is ButtonBase or Hyperlink or Thumb or ScrollBar || at is TextBox { IsReadOnly: false })
            {
                return true;
            }
        }

        return false;
    }

    private static T? Above<T>(DependencyObject? from)
        where T : DependencyObject
    {
        for (DependencyObject? at = from; at is not null; at = Parent(at))
        {
            if (at is T found)
            {
                return found;
            }
        }

        return null;
    }

    private static DependencyObject? Parent(DependencyObject element) =>
        (element is Visual ? VisualTreeHelper.GetParent(element) : null) ?? LogicalTreeHelper.GetParent(element);
}
