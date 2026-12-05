using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Theseus.App.Controls.Selection;

/// <summary>A TextBlock's text, its runs and links included.</summary>
internal sealed class TextBlockPiece(TextBlock block) : TextPiece(block)
{
    public override string Text => new TextRange(block.ContentStart, block.ContentEnd).Text;

    public override int IndexAt(Point inElement)
    {
        TextPointer? position = block.GetPositionFromPoint(inElement, snapToText: true);

        return position is null ? 0 : new TextRange(block.ContentStart, position).Text.Length;
    }

    protected override Rect CaretAt(int index) =>
        PositionAt(index).GetCharacterRect(index == 0 ? LogicalDirection.Forward : LogicalDirection.Backward);

    private TextPointer PositionAt(int index)
    {
        int left = index;

        for (TextPointer? at = block.ContentStart; at is not null && at.CompareTo(block.ContentEnd) < 0; at = at.GetNextContextPosition(LogicalDirection.Forward))
        {
            if (at.GetPointerContext(LogicalDirection.Forward) != TextPointerContext.Text)
            {
                continue;
            }

            int run = at.GetTextRunLength(LogicalDirection.Forward);

            if (left <= run)
            {
                return at.GetPositionAtOffset(left) ?? block.ContentEnd;
            }

            left -= run;
        }

        return block.ContentEnd;
    }
}
