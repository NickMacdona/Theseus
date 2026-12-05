using System.Windows;
using System.Windows.Controls;

namespace Theseus.App.Controls.Selection;

/// <summary>A read-only text box's text.</summary>
internal sealed class TextBoxPiece(TextBox box) : TextPiece(box)
{
    public override string Text => box.Text;

    public override int IndexAt(Point inElement)
    {
        int index = box.GetCharacterIndexFromPoint(inElement, snapToText: true);

        if (index < 0)
        {
            return 0;
        }

        Rect before = box.GetRectFromCharacterIndex(index);
        Rect after = box.GetRectFromCharacterIndex(index, trailingEdge: true);

        return inElement.X > (before.Left + after.Left) / 2 ? index + 1 : index;
    }

    protected override Rect CaretAt(int index) => index >= box.Text.Length && index > 0
        ? box.GetRectFromCharacterIndex(index - 1, trailingEdge: true)
        : box.GetRectFromCharacterIndex(index);
}
