using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Theseus.App.Controls.Selection;

/// <summary>A pane's text elements in reading order: shown ones only, and none that is left out of copying or that a person types in.</summary>
internal static class TextPieceWalker
{
    public static List<TextPiece> Walk(DependencyObject pane)
    {
        List<TextPiece> pieces = [];
        Visit(pane, pieces);

        return pieces;
    }

    private static void Visit(DependencyObject at, List<TextPiece> pieces)
    {
        if (at is UIElement { IsVisible: false } || CopiedAs.GetIsLeftOut(at))
        {
            return;
        }

        switch (at)
        {
            case TextBlock block when block.Text.Length > 0:
                pieces.Add(new TextBlockPiece(block));

                return;
            case TextBox { IsReadOnly: true } box when box.Text.Length > 0:
                pieces.Add(new TextBoxPiece(box));

                return;
            case TextBox:
                return;
        }

        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(at); index++)
        {
            Visit(VisualTreeHelper.GetChild(at, index), pieces);
        }
    }
}
