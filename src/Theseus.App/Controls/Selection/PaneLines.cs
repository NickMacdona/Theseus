using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Theseus.App.Controls.Selection;

/// <summary>
/// The text lines a pane shows, in reading order, with where each is drawn, read once and kept while a press or a layout
/// lasts. Hidden text, text a person types and the words on command buttons are not among them.
/// </summary>
internal sealed class PaneLines
{
    private static readonly string[] CommandButtonStyles = ["CommandButton", "ToolButton", "ToolIcon"];

    private readonly FrameworkElement _pane;
    private readonly List<Style> _commandStyles;

    public PaneLines(FrameworkElement pane)
    {
        _pane = pane;
        _commandStyles = [.. CommandButtonStyles.Select(pane.TryFindResource).OfType<Style>()];
        Visit(pane);
        Bounds = [.. Lines.Select(line => line.BoundsIn(pane))];
    }

    public List<TextPiece> Lines { get; } = [];

    public List<Rect> Bounds { get; }

    public int IndexOf(FrameworkElement? element) => Lines.FindIndex(line => ReferenceEquals(line.Element, element));

    // The nearest line to a point, nearer down the page counting far more than nearer across, then its nearest letter.
    public TextSpot SpotAt(Point inPane)
    {
        if (Lines.Count == 0)
        {
            return default;
        }

        int nearest = 0;
        double distance = double.MaxValue;

        for (int line = 0; line < Bounds.Count; line++)
        {
            Rect box = Bounds[line];
            double across = inPane.X < box.Left ? box.Left - inPane.X : Math.Max(0, inPane.X - box.Right);
            double down = inPane.Y < box.Top ? box.Top - inPane.Y : Math.Max(0, inPane.Y - box.Bottom);
            double weighed = (down * 1000) + across;

            if (weighed < distance)
            {
                distance = weighed;
                nearest = line;
            }
        }

        TextPiece piece = Lines[nearest];
        Point inLine = _pane.TransformToDescendant(piece.Element).Transform(inPane);

        return new TextSpot(nearest, Math.Clamp(piece.IndexAt(inLine), 0, piece.Text.Length));
    }

    private void Visit(DependencyObject at)
    {
        if (at is UIElement { IsVisible: false } || (at is ButtonBase button && IsACommand(button)))
        {
            return;
        }

        switch (at)
        {
            case TextBlock block when block.Text.Length > 0:
                Lines.Add(new TextBlockPiece(block));

                return;
            case TextBox { IsReadOnly: true } box when box.Text.Length > 0:
                Lines.Add(new TextBoxPiece(box));

                return;
            case TextBox:
                return;
        }

        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(at); index++)
        {
            Visit(VisualTreeHelper.GetChild(at, index));
        }
    }

    // A command button's words say what it does, not what the pane says, so they are not copied. Links and headings are.
    private bool IsACommand(ButtonBase button)
    {
        for (Style? style = button.Style; style is not null; style = style.BasedOn)
        {
            if (_commandStyles.Contains(style))
            {
                return true;
            }
        }

        return false;
    }
}
