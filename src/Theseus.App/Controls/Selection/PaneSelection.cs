using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Theseus.App.Services;
using Theseus.Model.Primitives;

namespace Theseus.App.Controls.Selection;

/// <summary>
/// The selection in one pane, as in a document: a drag from one letter to another across every line the pane shows,
/// Select all and Copy. Mark a pane with <c>selection:PaneSelection.IsPane="True"</c>. Buttons, links and boxes a person
/// types in keep their presses. A heading's click runs on release, so a drag that starts on it runs nothing.
/// </summary>
public sealed class PaneSelection
{
    /// <summary>Makes the element a pane whose text is selected and copied as one document.</summary>
    public static readonly DependencyProperty IsPaneProperty = DependencyProperty.RegisterAttached(
        "IsPane", typeof(bool), typeof(PaneSelection), new PropertyMetadata(false, OnIsPaneChanged));

    /// <summary>The selection of a pane.</summary>
    public static readonly DependencyProperty SelectionProperty = DependencyProperty.RegisterAttached(
        "Selection", typeof(PaneSelection), typeof(PaneSelection), new PropertyMetadata(null));

    private readonly FrameworkElement _pane;
    private PaneLines _lines;
    private TextSpot _anchor;
    private TextSpot _end;
    private FrameworkElement? _anchorElement;
    private FrameworkElement? _endElement;
    private Point _pressedAt;
    private bool _pressed;
    private bool _dragging;
    private (UIElement Element, MouseBinding Binding)? _heldClick;
    private SelectionHighlight? _highlight;
    private ScrollViewer? _scroller;

    private PaneSelection(FrameworkElement pane)
    {
        _pane = pane;
        _lines = new PaneLines(pane);
        pane.Focusable = true;
        pane.FocusVisualStyle = null;
        KeyboardNavigation.SetIsTabStop(pane, false);
        pane.PreviewMouseLeftButtonDown += OnPress;
        pane.PreviewMouseMove += OnMove;
        pane.PreviewMouseLeftButtonUp += OnRelease;
        pane.LostMouseCapture += (_, _) => _dragging = false;
        pane.PreviewKeyDown += OnKey;
        pane.ContextMenuOpening += OnMenuOpening;
        pane.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, e) => { Copy(); e.Handled = true; }, (_, e) => { e.CanExecute = HasSelection; e.Handled = true; }));
        pane.CommandBindings.Add(new CommandBinding(ApplicationCommands.SelectAll, (_, e) => { SelectAll(); e.Handled = true; }, (_, e) => { e.CanExecute = true; e.Handled = true; }));
        pane.Loaded += (_, _) => WatchScrolling();
        pane.LayoutUpdated += (_, _) => FollowLayout();
    }

    /// <summary>Whether any text is selected.</summary>
    public bool HasSelection => _anchor.CompareTo(_end) != 0;

    /// <summary>Sets <see cref="IsPaneProperty"/>.</summary>
    public static void SetIsPane(DependencyObject element, bool value) => element.SetValue(IsPaneProperty, value);

    /// <summary>Selects every line the pane shows.</summary>
    public void SelectAll()
    {
        ReadLines();

        if (_lines.Lines.Count == 0)
        {
            return;
        }

        Set(new TextSpot(0, 0), new TextSpot(_lines.Lines.Count - 1, _lines.Lines[^1].Text.Length));
    }

    /// <summary>Selects from the letter nearest one point to the letter nearest another, both in the pane's own units.</summary>
    public void SelectBetween(Point from, Point to)
    {
        ReadLines();
        Set(_lines.SpotAt(from), _lines.SpotAt(to));
    }

    /// <summary>Clears the selection.</summary>
    public void Clear() => Set(default, default);

    /// <summary>The selection as plain text, in reading order.</summary>
    public string SelectedText() => Copied().Text;

    /// <summary>Puts the selection on the clipboard, and tells a screen reader how many lines went.</summary>
    public void Copy()
    {
        if (!HasSelection)
        {
            return;
        }

        PlainTextCopy copied = Copied();

        if (ClipboardText.TryCopy(copied.Text))
        {
            UIElementAutomationPeer.CreatePeerForElement(_pane)?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted,
                AutomationNotificationProcessing.ImportantMostRecent,
                copied.LineCount == 1 ? "Copied, 1 line" : $"Copied, {copied.LineCount} lines", "TextCopied");
        }
    }

    private static void OnIsPaneChanged(DependencyObject element, DependencyPropertyChangedEventArgs change)
    {
        if (element is FrameworkElement pane && change.NewValue is true && pane.GetValue(SelectionProperty) is null)
        {
            pane.SetValue(SelectionProperty, new PaneSelection(pane));
        }
    }

    private PlainTextCopy Copied() => new([.. Parts().Select(part => part.Line.Placed(_pane, part.Start, part.End))]);

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        DependencyObject? source = e.OriginalSource as DependencyObject;
        _heldClick = null;

        if (IsAControl(source))
        {
            return;
        }

        _pane.Focus();
        _pressed = true;
        _pressedAt = e.GetPosition(_pane);
        ReadLines();
        TextSpot at = _lines.SpotAt(_pressedAt);

        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && HasSelection)
        {
            Set(_anchor, at);
            e.Handled = true;

            return;
        }

        Set(at, at);
        _heldClick = ClickOn(source);

        // A read-only box would start a selection of its own, inside itself alone; a heading would act on the press.
        if (_heldClick is not null || Above<TextBox>(source) is { IsReadOnly: true })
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

            _heldClick = null;
            _dragging = _pane.CaptureMouse();
        }

        Set(_anchor, _lines.SpotAt(at));
    }

    private void OnRelease(object sender, MouseButtonEventArgs e)
    {
        _pressed = false;

        if (_dragging)
        {
            _dragging = false;
            _pane.ReleaseMouseCapture();
            e.Handled = true;

            return;
        }

        // No drag, so the pointer is still within a drag's distance of where the press was: on the same heading.
        if (_heldClick is (UIElement element, MouseBinding binding) && binding.Command is { } command)
        {
            _heldClick = null;
            e.Handled = true;
            IInputElement target = binding.CommandTarget ?? element;

            if (command is RoutedCommand routed)
            {
                routed.Execute(binding.CommandParameter, target);
            }
            else if (command.CanExecute(binding.CommandParameter))
            {
                command.Execute(binding.CommandParameter);
            }
        }

        _heldClick = null;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && HasSelection)
        {
            Clear();
            e.Handled = true;
        }
    }

    // In the pane, a read-only box's own Copy and Select all are the pane's, since a press there selects across the pane.
    private void OnMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && Above<TextBox>(source) is { IsReadOnly: true, ContextMenu: { } menu })
        {
            foreach (MenuItem item in menu.Items.OfType<MenuItem>())
            {
                item.CommandTarget = _pane;
            }
        }
    }

    private void ReadLines() => _lines = new PaneLines(_pane);

    private void Set(TextSpot anchor, TextSpot end)
    {
        _anchor = anchor;
        _end = end;
        _anchorElement = ElementOf(anchor);
        _endElement = ElementOf(end);
        Draw();
    }

    private FrameworkElement? ElementOf(TextSpot spot) => spot.Line < _lines.Lines.Count ? _lines.Lines[spot.Line].Element : null;

    // The pane's text moves when it is laid out again: a refresh of the board, a fold, a resize. The selection follows its
    // two ends while both are still shown, and clears once either goes.
    private void FollowLayout()
    {
        if (!HasSelection || _dragging && _lines.Lines.All(line => line.Element.IsDescendantOf(_pane)))
        {
            return;
        }

        if (!IsShown(_anchorElement) || !IsShown(_endElement))
        {
            EndDrag();
            Clear();

            return;
        }

        List<Rect> before = _lines.Bounds;
        ReadLines();
        int anchorLine = _lines.IndexOf(_anchorElement);
        int endLine = _lines.IndexOf(_endElement);

        if (anchorLine < 0 || endLine < 0)
        {
            EndDrag();
            Clear();

            return;
        }

        TextSpot anchor = new(anchorLine, Math.Min(_anchor.Index, _lines.Lines[anchorLine].Text.Length));
        TextSpot end = new(endLine, Math.Min(_end.Index, _lines.Lines[endLine].Text.Length));

        if (anchor != _anchor || end != _end || !before.SequenceEqual(_lines.Bounds))
        {
            Set(anchor, end);
        }
    }

    private void EndDrag()
    {
        _pressed = false;

        if (_dragging)
        {
            _dragging = false;
            _pane.ReleaseMouseCapture();
        }
    }

    private bool IsShown(FrameworkElement? element) => element is { IsVisible: true } && element.IsDescendantOf(_pane);

    private IEnumerable<(int Index, TextPiece Line, int Start, int End)> Parts()
    {
        if (!HasSelection)
        {
            yield break;
        }

        TextSpot from = _anchor.EarlierOf(_end);
        TextSpot to = _anchor.LaterOf(_end);
        List<TextPiece> lines = _lines.Lines;

        for (int line = from.Line; line <= to.Line && line < lines.Count; line++)
        {
            int start = line == from.Line ? from.Index : 0;
            int end = line == to.Line ? Math.Min(to.Index, lines[line].Text.Length) : lines[line].Text.Length;

            if (end > start)
            {
                yield return (line, lines[line], start, end);
            }
        }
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
        _highlight.Show([.. Parts().Where(part => _lines.Bounds[part.Index].IntersectsWith(shown))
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

    // The nearest element under the pane, from the press up, that a left click acts on through a mouse binding.
    private (UIElement, MouseBinding)? ClickOn(DependencyObject? source)
    {
        for (DependencyObject? at = source; at is not null && !ReferenceEquals(at, _pane); at = Parent(at))
        {
            if (at is UIElement element && element.InputBindings.OfType<MouseBinding>().FirstOrDefault(IsALeftClick) is { } binding)
            {
                return (element, binding);
            }
        }

        return null;
    }

    private static bool IsALeftClick(MouseBinding binding) =>
        binding.Gesture is MouseGesture { MouseAction: MouseAction.LeftClick, Modifiers: ModifierKeys.None };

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
