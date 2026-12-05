using System.Diagnostics;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Theseus.App.Text;
using Theseus.Model.Markdown;

namespace Theseus.App.Markdown;

/// <summary>
/// Draws Markdown natively in WPF, without a browser engine or a new package (1.1e AC 23): every colour is a theme
/// resource reference, so light and dark follow the app.
/// </summary>
public static class MarkdownRenderer
{
    /// <summary>The monospace face for code.</summary>
    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Courier New");

    /// <summary>A document of blocks <see cref="MarkdownParser.Blocks"/> parsed, which a window may do off its own thread.</summary>
    public static FlowDocument Render(IReadOnlyList<MarkdownBlock> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);

        FlowDocument document = new FlowDocument
        {
            PagePadding = new Thickness(4),
            MaxPageWidth = 640,
            FontFamily = TypeRamp.UiFont,
            FontSize = TypeRamp.Body,
            TextAlignment = TextAlignment.Left,
        };
        document.SetResourceReference(TextElement.ForegroundProperty, "TextFillColorPrimaryBrush");
        List? list = null;
        MarkdownBlockKind? listKind = (MarkdownBlockKind?)null;
        int listDepth = -1;
        string introduction = string.Empty;

        foreach (MarkdownBlock block in blocks)
        {
            bool isItem = block.Kind is MarkdownBlockKind.Bullet or MarkdownBlockKind.Numbered or MarkdownBlockKind.Task;

            if (!isItem)
            {
                list = null;
                listKind = null;
                listDepth = -1;
                document.Blocks.Add(block.Kind == MarkdownBlockKind.Diagram ? DiagramOf(block, introduction) : BlockOf(block));
                introduction = block.Kind == MarkdownBlockKind.Paragraph ? PlainText(block.Text) : string.Empty;

                continue;
            }

            MarkdownBlockKind kind = block.Kind == MarkdownBlockKind.Task ? MarkdownBlockKind.Bullet : block.Kind;

            if (list is null || listKind != kind || listDepth != block.Depth)
            {
                list = new List
                {
                    MarkerStyle = block.Kind switch
                    {
                        MarkdownBlockKind.Numbered => TextMarkerStyle.Decimal,
                        MarkdownBlockKind.Task => TextMarkerStyle.None,
                        _ => block.Depth == 0 ? TextMarkerStyle.Disc : TextMarkerStyle.Circle,
                    },
                    StartIndex = block.Kind == MarkdownBlockKind.Numbered ? Math.Max(1, block.Number) : 1,
                    Margin = new Thickness(20 * (block.Depth + 1), 4, 0, 4),
                    Padding = new Thickness(0),
                };
                listKind = kind;
                listDepth = block.Depth;
                document.Blocks.Add(list);
            }

            Paragraph paragraph = new() { Margin = new Thickness(0, 0, 0, 4) };

            if (block.Kind == MarkdownBlockKind.Task)
            {
                paragraph.Inlines.Add(new Run(block.IsChecked ? "☑ " : "☐ ") { FontFamily = new FontFamily("Segoe UI Symbol") });
            }

            AddInlines(paragraph.Inlines, block.Text);
            list.ListItems.Add(new ListItem(paragraph));
        }

        return document;
    }

    /// <summary>Opens a link's web address in the browser; any other address is left alone.</summary>
    public static void Follow(Uri? address)
    {
        if (address is { IsAbsoluteUri: true } && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp))
        {
            Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
        }
    }

    private static Block BlockOf(MarkdownBlock block)
    {
        switch (block.Kind)
        {
            case MarkdownBlockKind.Heading:
            {
                Paragraph heading = new()
                {
                    FontSize = block.Level switch { 1 => TypeRamp.Subtitle, 2 => TypeRamp.BodyLarge, _ => TypeRamp.Body },
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, block.Level <= 2 ? 16 : 12, 0, 4),
                };
                AddInlines(heading.Inlines, block.Text);

                return heading;
            }

            case MarkdownBlockKind.Code:
            {
                Paragraph code = new(new Run(block.Text))
                {
                    FontFamily = Mono,
                    FontSize = TypeRamp.Caption,
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 4, 0, 8),
                    BorderThickness = new Thickness(1),
                };
                code.SetResourceReference(TextElement.BackgroundProperty, "ControlFillColorSecondaryBrush");
                code.SetResourceReference(Block.BorderBrushProperty, "CardStrokeColorDefaultBrush");

                return code;
            }

            case MarkdownBlockKind.Quote:
            {
                Paragraph quote = new()
                {
                    Padding = new Thickness(12, 4, 0, 4),
                    Margin = new Thickness(0, 4, 0, 8),
                    BorderThickness = new Thickness(3, 0, 0, 0),
                };
                quote.SetResourceReference(Block.BorderBrushProperty, "AccentFillColorDefaultBrush");
                quote.SetResourceReference(TextElement.ForegroundProperty, "TextFillColorSecondaryBrush");
                AddInlines(quote.Inlines, block.Text);

                return quote;
            }

            case MarkdownBlockKind.Rule:
            {
                Paragraph rule = new() { Margin = new Thickness(0, 8, 0, 8), BorderThickness = new Thickness(0, 0, 0, 1), FontSize = 2 };
                rule.SetResourceReference(Block.BorderBrushProperty, "CardStrokeColorDefaultBrush");

                return rule;
            }

            case MarkdownBlockKind.Table:
                return TableOf(block);

            default:
            {
                Paragraph paragraph = new() { Margin = new Thickness(0, 4, 0, 8) };
                AddInlines(paragraph.Inlines, block.Text);

                return paragraph;
            }
        }
    }

    // A screen reader reads the sentence before a diagram for its picture, so the diagram is named by what it shows.
    private static BlockUIContainer DiagramOf(MarkdownBlock block, string introduction) =>
        new(new DiagramView(block.Text, introduction, block.Line)) { Margin = new Thickness(0) };

    private static string PlainText(string inline) => string.Concat(MarkdownParser.Inlines(inline).Select(span => span.Text));

    private static Table TableOf(MarkdownBlock block)
    {
        Table table = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 8), BorderThickness = new Thickness(1, 1, 0, 0) };
        table.SetResourceReference(Block.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        int columns = block.Rows.Max(row => row.Count);

        for (int column = 0; column < columns; column++)
        {
            table.Columns.Add(new TableColumn { Width = GridLength.Auto });
        }

        TableRowGroup group = new TableRowGroup();
        table.RowGroups.Add(group);

        foreach ((IReadOnlyList<string>? cells, int index) in block.Rows.Select((row, index) => (row, index)))
        {
            TableRow row = new TableRow();

            for (int column = 0; column < columns; column++)
            {
                Paragraph paragraph = new Paragraph { Margin = new Thickness(0) };
                AddInlines(paragraph.Inlines, column < cells.Count ? cells[column] : string.Empty);
                TableCell cell = new(paragraph) { Padding = new Thickness(8, 4, 8, 4), BorderThickness = new Thickness(0, 0, 1, 1) };
                cell.SetResourceReference(TableCell.BorderBrushProperty, "CardStrokeColorDefaultBrush");

                if (index == 0)
                {
                    cell.FontWeight = FontWeights.SemiBold;
                    cell.SetResourceReference(TableCell.BackgroundProperty, "ControlFillColorSecondaryBrush");
                }

                row.Cells.Add(cell);
            }

            group.Rows.Add(row);
        }

        return table;
    }

    private static void AddInlines(InlineCollection inlines, string text)
    {
        foreach (MarkdownInline span in MarkdownParser.Inlines(text))
        {
            switch (span.Kind)
            {
                case MarkdownInlineKind.Strong:
                {
                        // What is inside bold or italic is read again, so code or a link in it is drawn (review of PR 5, 7).
                        Bold bold = new Bold();
                    AddInlines(bold.Inlines, span.Text);
                    inlines.Add(bold);

                    break;
                }

                case MarkdownInlineKind.Emphasis:
                {
                        Italic italic = new Italic();
                    AddInlines(italic.Inlines, span.Text);
                    inlines.Add(italic);

                    break;
                }
                case MarkdownInlineKind.Code:
                {
                    Run code = new(span.Text) { FontFamily = Mono, FontSize = TypeRamp.Caption };
                    code.SetResourceReference(TextElement.BackgroundProperty, "ControlFillColorSecondaryBrush");
                    inlines.Add(code);

                    break;
                }

                case MarkdownInlineKind.Link:
                {
                        Hyperlink link = new Hyperlink(new Run(span.Text)) { ToolTip = span.Url };

                    if (Uri.TryCreate(span.Url, UriKind.Absolute, out Uri? address))
                    {
                        link.NavigateUri = address;
                    }

                    link.SetResourceReference(TextElement.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
                    link.RequestNavigate += (_, e) =>
                    {
                        Follow(e.Uri);
                        e.Handled = true;
                    };
                    inlines.Add(link);

                    break;
                }

                default:
                    inlines.Add(new Run(span.Text));

                    break;
            }
        }
    }
}
