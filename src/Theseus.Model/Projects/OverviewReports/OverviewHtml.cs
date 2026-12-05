using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Theseus.Model.Markdown;

namespace Theseus.Model.Projects;

/// <summary>
/// An overview report as one self-contained page for print: its Markdown in system fonts with no branding, each diagram
/// as a vector drawing set into the page, or its code and why it did not draw. The page runs no script and loads nothing.
/// </summary>
public sealed partial class OverviewHtml
{
    private const string Style =
        "@page{size:A4;margin:18mm 16mm}body{font-family:'Segoe UI',sans-serif;font-size:10.5pt;line-height:1.45;color:#1b1b1b}"
        + "h1{font-size:20pt}h2{font-size:15pt;border-bottom:1px solid #ccc;padding-bottom:2pt;margin-top:18pt}h3{font-size:12.5pt}"
        + "h4{font-size:11pt}h2,h3,h4{break-after:avoid}table{border-collapse:collapse;margin:6pt 0;width:100%}"
        + "th,td{border:1px solid #bbb;padding:3pt 5pt;text-align:left;vertical-align:top}th{background:#f0f0f0}"
        + "code,pre{font-family:Consolas,monospace;font-size:9pt}pre{background:#f5f5f5;padding:6pt;white-space:pre-wrap}"
        + "blockquote{border-left:3pt solid #999;margin:6pt 0;padding:2pt 8pt;color:#333;background:#fafafa}"
        + "figure{margin:8pt 0;break-inside:avoid}figure svg{max-width:100%;height:auto;max-height:240mm}ul,ol{margin:4pt 0}li{margin:1pt 0}"
        + ".broken{color:#a00}li.task{list-style:none;margin-left:-14pt}";

    /// <summary>The page for a report's Markdown, its diagrams drawn in order; a diagram with no drawing shows as code.</summary>
    public string Page(string title, string markdown, IReadOnlyList<DiagramDrawing> drawings)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(markdown);
        ArgumentNullException.ThrowIfNull(drawings);

        StringBuilder html = new("<!DOCTYPE html><html><head><meta charset=\"utf-8\">");
        html.Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; img-src data:\">")
            .Append($"<title>{Encode(title)}</title><style>{Style}</style></head><body>");
        IReadOnlyList<MarkdownBlock> blocks = MarkdownParser.Blocks(markdown);
        int diagram = 0;
        string? list = null;

        foreach (MarkdownBlock block in blocks)
        {
            string? kind = block.Kind switch
            {
                MarkdownBlockKind.Bullet or MarkdownBlockKind.Task => "ul",
                MarkdownBlockKind.Numbered => "ol",
                _ => null,
            };

            if (kind != list)
            {
                html.Append(list is null ? string.Empty : $"</{list}>").Append(kind is null ? string.Empty : $"<{kind}>");
                list = kind;
            }

            html.Append(block.Kind == MarkdownBlockKind.Diagram
                ? Diagram(block, diagram < drawings.Count ? drawings[diagram] : null, diagram++)
                : Block(block));
        }

        return html.Append(list is null ? string.Empty : $"</{list}>").Append("</body></html>").ToString();
    }

    private static string Block(MarkdownBlock block) => block.Kind switch
    {
        MarkdownBlockKind.Heading => $"<h{block.Level}>{Inline(block.Text)}</h{block.Level}>",
        MarkdownBlockKind.Paragraph => $"<p>{Inline(block.Text)}</p>",
        MarkdownBlockKind.Bullet or MarkdownBlockKind.Numbered => $"<li{Indent(block)}>{Inline(block.Text)}</li>",
        MarkdownBlockKind.Task => $"<li class=\"task\"{Indent(block)}>{(block.IsChecked ? "&#9745;" : "&#9744;")} {Inline(block.Text)}</li>",
        MarkdownBlockKind.Code => $"<pre>{Encode(block.Text)}</pre>",
        MarkdownBlockKind.Quote => $"<blockquote>{Inline(block.Text)}</blockquote>",
        MarkdownBlockKind.Table => Table(block),
        MarkdownBlockKind.Rule => "<hr>",
        _ => $"<p>{Inline(block.Text)}</p>",
    };

    private static string Indent(MarkdownBlock block) => block.Depth > 0 ? $" style=\"margin-left:{block.Depth * 16}pt\"" : string.Empty;

    private static string Table(MarkdownBlock block)
    {
        StringBuilder html = new("<table>");

        for (int row = 0; row < block.Rows.Count; row++)
        {
            string cell = row == 0 ? "th" : "td";
            html.Append("<tr>").Append(string.Concat(block.Rows[row].Select(text => $"<{cell}>{Inline(text)}</{cell}>"))).Append("</tr>");
        }

        return html.Append("</table>").ToString();
    }

    private static string Diagram(MarkdownBlock block, DiagramDrawing? drawing, int index)
    {
        if (drawing is { IsDrawn: true, Svg.Length: > 0 } && RootId().Match(drawing.Svg) is { Success: true } root)
        {
            string id = Regex.Escape(root.Groups[1].Value);
            string svg = Regex.Replace(drawing.Svg, $"(?<![\\w-]){id}(?!\\d)", $"overview-diagram-{index}");

            return $"<figure>{svg}</figure>";
        }

        string why = drawing?.Error ?? "It was not drawn: Microsoft Edge could not draw diagrams here.";

        return $"<pre>{Encode(block.Text)}</pre><p class=\"broken\">This diagram does not draw: {Encode(why)}</p>";
    }

    private static string Inline(string text)
    {
        StringBuilder html = new();

        foreach (MarkdownInline inline in MarkdownParser.Inlines(text.Replace("\n", " ", StringComparison.Ordinal)))
        {
            string shown = Encode(inline.Text);
            html.Append(inline.Kind switch
            {
                MarkdownInlineKind.Strong => $"<strong>{shown}</strong>",
                MarkdownInlineKind.Emphasis => $"<em>{shown}</em>",
                MarkdownInlineKind.Code => $"<code>{shown}</code>",
                MarkdownInlineKind.Link => $"<u>{shown}</u>",
                _ => shown,
            });
        }

        return html.ToString();
    }

    private static string Encode(string text) => WebUtility.HtmlEncode(text);

    [GeneratedRegex("^<svg[^>]*?\\sid=\"([^\"]+)\"")]
    private static partial Regex RootId();
}
