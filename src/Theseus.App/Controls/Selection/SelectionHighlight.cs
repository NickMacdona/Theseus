using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Theseus.App.Controls.Selection;

/// <summary>
/// The selection drawn over a pane in the selection colour. Its drawing is changed in place, never invalidated, so drawing
/// it does not lay the pane out again, which would redraw it again.
/// </summary>
internal sealed class SelectionHighlight : Adorner
{
    private readonly DrawingGroup _drawing = new();

    public SelectionHighlight(UIElement pane)
        : base(pane)
    {
        IsHitTestVisible = false;
    }

    public void Show(IReadOnlyList<Rect> rectangles)
    {
        Brush fill = SystemColors.HighlightBrush.Clone();
        fill.Opacity = 0.4;
        fill.Freeze();

        using DrawingContext context = _drawing.Open();

        foreach (Rect rectangle in rectangles)
        {
            context.DrawRectangle(fill, null, rectangle);
        }
    }

    protected override void OnRender(DrawingContext drawingContext) => drawingContext.DrawDrawing(_drawing);
}
