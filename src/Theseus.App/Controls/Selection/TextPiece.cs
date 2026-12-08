using System.Windows;
using System.Windows.Media;
using Theseus.Model.Primitives;

namespace Theseus.App.Controls.Selection;

/// <summary>One text element of a pane, as its selection sees it: its text, the letter under a point, and where a run of its letters is drawn.</summary>
internal abstract class TextPiece(FrameworkElement element)
{
    public FrameworkElement Element { get; } = element;

    public abstract string Text { get; }

    public abstract int IndexAt(Point inElement);

    protected abstract Rect CaretAt(int index);

    public bool IsShownIn(Visual pane) => Element.IsVisible && Element.IsDescendantOf(pane);

    public Rect BoundsIn(Visual pane) => Element.TransformToAncestor(pane).TransformBounds(new Rect(Element.RenderSize));

    public PlacedText Placed(Visual pane, int start, int end)
    {
        Rect bounds = BoundsIn(pane);
        return new PlacedText(Text[start..end], bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }

    // A whole line is drawn as its box, and only a part line letter by letter, so selecting a long pane stays quick.
    public IEnumerable<Rect> DrawnIn(Visual pane, int start, int end)
    {
        // A refresh can take a line out of the pane between a move and its drawing.
        if (end <= start || !Element.IsDescendantOf(pane))
        {
            yield break;
        }

        if (start == 0 && end == Text.Length)
        {
            yield return BoundsIn(pane);

            yield break;
        }

        GeneralTransform toPane = Element.TransformToAncestor(pane);
        Rect first = CaretAt(start);
        Rect last = CaretAt(end);

        if (Math.Abs(first.Top - last.Top) < 1)
        {
            yield return toPane.TransformBounds(new Rect(first.Left, first.Top, Math.Max(0, last.Left - first.Left), first.Height));

            yield break;
        }

        yield return toPane.TransformBounds(new Rect(first.Left, first.Top, Math.Max(0, Element.ActualWidth - first.Left), first.Height));

        if (last.Top > first.Bottom)
        {
            yield return toPane.TransformBounds(new Rect(0, first.Bottom, Element.ActualWidth, last.Top - first.Bottom));
        }

        yield return toPane.TransformBounds(new Rect(0, last.Top, Math.Max(0, last.Left), last.Height));
    }
}
