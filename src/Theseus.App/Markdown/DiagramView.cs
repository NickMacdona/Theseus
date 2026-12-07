using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Theseus.App.Text;
using Theseus.Model.Markdown;

namespace Theseus.App.Markdown;

/// <summary>
/// A Mermaid diagram in a Markdown document: its code and a "drawing" line until its picture arrives, then the picture,
/// with Show code and Copy Mermaid under it. A picture wider than the page shrinks to fit, but never so far that its text
/// becomes hard to read: past that it keeps its size and scrolls sideways. A diagram that does not draw keeps its code, with why in plain words and the
/// parser's own message. It is drawn again when the theme or the screen's scale changes.
/// </summary>
public sealed class DiagramView : StackPanel
{
    /// <summary>The theme's text brush, followed so a change of theme draws the diagram again in the new one.</summary>
    public static readonly DependencyProperty ThemeTextBrushProperty = DependencyProperty.Register(nameof(ThemeTextBrush), typeof(Brush),
        typeof(DiagramView), new PropertyMetadata(null, (view, _) => ((DiagramView)view).OnThemeChanged()));

    /// <summary>What the line under the code says while the picture is being drawn.</summary>
    public const string DrawingLine = "Drawing the diagram…";

    // Mermaid's smallest labels are 14 pixels; at this scale they are about 12, the smallest text Windows shows.
    private const double SmallestScale = 0.85;

    private readonly Image _image;
    private readonly ScrollViewer _scroller;
    private readonly Border _code;
    private readonly TextBlock _status;
    private readonly TextBlock _parser;
    private readonly StackPanel _actions;
    private readonly Button _showCode;
    private DiagramStyle? _drawnIn;
    private bool _hasPicture;
    private bool _isCodeShown;

    /// <summary>Creates the view of one diagram.</summary>
    /// <param name="text">The diagram's Mermaid text.</param>
    /// <param name="introduction">The sentence that introduces it, which a screen reader reads for the picture.</param>
    /// <param name="line">The line of its document, from 1, where its opening fence is.</param>
    public DiagramView(string text, string introduction, int line)
    {
        Text = text ?? string.Empty;
        Line = line;
        Introduction = string.IsNullOrWhiteSpace(introduction) ? "Diagram" : introduction;
        Margin = new Thickness(0, 4, 0, 8);
        HorizontalAlignment = HorizontalAlignment.Left;

        _image = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left,
            Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(_image, Introduction);
        AutomationProperties.SetHelpText(_image, "Diagram");
        _scroller = new ScrollViewer { Content = _image, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Visibility = Visibility.Collapsed };
        _scroller.PreviewMouseWheel += OnWheel;

        TextBlock code = new() { Text = Text, FontFamily = MarkdownRenderer.Mono, FontSize = TypeRamp.Caption, TextWrapping = TextWrapping.NoWrap };
        _code = new Border { Child = code, Padding = new Thickness(8, 4, 8, 4), BorderThickness = new Thickness(1) };
        _code.SetResourceReference(Border.BackgroundProperty, "ControlFillColorSecondaryBrush");
        _code.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        AutomationProperties.SetName(_code, "Mermaid code");

        _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
        _status.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        _parser = new TextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = MarkdownRenderer.Mono, FontSize = TypeRamp.Caption,
            Margin = new Thickness(0, 2, 0, 0), Visibility = Visibility.Collapsed };
        _parser.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        AutomationProperties.SetName(_parser, "Mermaid's message");

        _showCode = Action("Show code", ToggleCode);
        _showCode.Visibility = Visibility.Collapsed;
        Button copy = Action("Copy Mermaid", () => Clipboard.SetText(Text));
        _actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        _actions.Children.Add(_showCode);
        _actions.Children.Add(copy);

        Children.Add(_scroller);
        Children.Add(_code);
        Children.Add(_status);
        Children.Add(_parser);
        Children.Add(_actions);

        SetResourceReference(ThemeTextBrushProperty, "TextFillColorPrimaryBrush");
        Loaded += (_, _) => Draw();
    }

    /// <summary>Raised once, when the diagram is first drawn or shown as code.</summary>
    public event EventHandler? Resolved;

    /// <summary>The diagram's Mermaid text.</summary>
    public string Text { get; }

    /// <summary>The line of its document, from 1, where its opening fence is.</summary>
    public int Line { get; }

    /// <summary>Why it does not draw, or null when it drew, is still drawing, or no diagram can be drawn here.</summary>
    public DiagramProblem? Problem { get; private set; }

    /// <summary>The sentence that introduces it.</summary>
    public string Introduction { get; }

    /// <summary>Whether it has been drawn, or shown as code with why, at least once.</summary>
    public bool IsResolved { get; private set; }

    /// <summary>Whether its picture is shown.</summary>
    public bool HasPicture => _hasPicture;

    /// <summary>The line under the code: drawing, why it does not draw, or empty.</summary>
    public string StatusLine => _status.Visibility == Visibility.Visible ? _status.Text : string.Empty;

    /// <summary>The theme's text brush.</summary>
    public Brush? ThemeTextBrush
    {
        get => (Brush?)GetValue(ThemeTextBrushProperty);
        set => SetValue(ThemeTextBrushProperty, value);
    }

    /// <summary>The style it is drawn in now: the window's theme and its screen's scale.</summary>
    public DiagramStyle StyleNow() => new DiagramStyleReading().Of(this, ThemeTextBrush);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size constraint)
    {
        FitPicture(constraint.Width);

        return base.MeasureOverride(constraint);
    }

    // The page can arrange the diagram narrower than it measured it, as when its own scroll bar appears.
    /// <inheritdoc />
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        FitPicture(arrangeSize.Width);

        return base.ArrangeOverride(arrangeSize);
    }

    private void FitPicture(double available)
    {
        if (!_hasPicture || _image.Source is null)
        {
            return;
        }

        double natural = _image.MaxWidth;
        double fitted = double.IsInfinity(available) ? natural : Math.Min(natural, available);
        double width = Math.Max(fitted, natural * SmallestScale);

        if (double.IsNaN(_image.Width) || Math.Abs(_image.Width - width) > 0.5)
        {
            _image.Width = width;
        }
    }

    /// <inheritdoc />
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Draw();
    }

    private void OnThemeChanged()
    {
        if (IsLoaded)
        {
            Draw();
        }
    }

    private async void Draw()
    {
        DiagramStyle style = StyleNow();

        if (style == _drawnIn)
        {
            return;
        }

        _drawnIn = style;

        if (TryFindResource(DiagramPictures.ResourceKey) is not DiagramPictures pictures)
        {
            ShowCode(null, null);

            return;
        }

        if (!_hasPicture)
        {
            ShowStatus(DrawingLine);
        }

        DiagramPicture drawn = await pictures.DrawAsync(Text, style);

        if (style != _drawnIn)
        {
            return;
        }

        if (drawn.Picture is { } picture)
        {
            ShowPicture(picture, drawn.Drawing);
        }
        else if (drawn.Unavailable is { } why)
        {
            ShowCode($"This diagram is shown as code: {why}", null);
        }
        else
        {
            DiagramProblem problem = new DiagramErrorReading().Read(Text, drawn.Drawing.Error ?? string.Empty);
            ShowCode(problem.Sentence, problem.ParserMessage);
            Problem = problem;
        }
    }

    private void ShowPicture(System.Windows.Media.Imaging.BitmapSource picture, DiagramDrawing drawing)
    {
        _image.Source = picture;
        _image.MaxWidth = drawing.Width;
        _image.Visibility = Visibility.Visible;
        _scroller.Visibility = Visibility.Visible;
        _hasPicture = true;
        InvalidateMeasure();
        _isCodeShown = false;
        _code.Visibility = Visibility.Collapsed;
        _status.Visibility = Visibility.Collapsed;
        _parser.Visibility = Visibility.Collapsed;
        _showCode.Visibility = Visibility.Visible;
        _showCode.Content = "Show code";
        Resolve();
    }

    private void ShowCode(string? why, string? parser)
    {
        _hasPicture = false;
        Problem = null;
        _image.Visibility = Visibility.Collapsed;
        _scroller.Visibility = Visibility.Collapsed;
        _image.Source = null;
        _code.Visibility = Visibility.Visible;
        _showCode.Visibility = Visibility.Collapsed;
        _status.Text = why ?? string.Empty;
        _status.Visibility = why is null ? Visibility.Collapsed : Visibility.Visible;
        _parser.Text = parser ?? string.Empty;
        _parser.Visibility = parser is null ? Visibility.Collapsed : Visibility.Visible;
        Resolve();
    }

    private void ShowStatus(string line)
    {
        _status.Text = line;
        _status.Visibility = Visibility.Visible;
    }

    // The document scrolls up and down over a diagram; Shift and the wheel scroll a wide diagram sideways.
    private void OnWheel(object sender, MouseWheelEventArgs wheel)
    {
        wheel.Handled = true;

        if (Keyboard.Modifiers == ModifierKeys.Shift)
        {
            _scroller.ScrollToHorizontalOffset(_scroller.HorizontalOffset - wheel.Delta);

            return;
        }

        RaiseEvent(new MouseWheelEventArgs(wheel.MouseDevice, wheel.Timestamp, wheel.Delta) { RoutedEvent = MouseWheelEvent, Source = this });
    }

    private void ToggleCode()
    {
        _isCodeShown = !_isCodeShown;
        _code.Visibility = _isCodeShown ? Visibility.Visible : Visibility.Collapsed;
        _showCode.Content = _isCodeShown ? "Hide code" : "Show code";
    }

    private void Resolve()
    {
        if (IsResolved)
        {
            return;
        }

        IsResolved = true;
        Resolved?.Invoke(this, EventArgs.Empty);
    }

    private static Button Action(string label, Action act)
    {
        Button button = new() { Content = label, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(8, 2, 8, 2) };
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => act();

        return button;
    }
}
