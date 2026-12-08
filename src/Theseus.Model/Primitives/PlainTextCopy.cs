using System.Text;

namespace Theseus.Model.Primitives;

/// <summary>
/// The plain text a copy puts on the clipboard, made from the text a pane shows in reading order: text on one row is
/// joined by two spaces, a gap between blocks is a blank line, indented text stays indented two spaces a step, a box
/// drawn ticked or empty is <c>[x]</c> or <c>[ ]</c>, and other icons are left out.
/// </summary>
public sealed class PlainTextCopy
{
    private const string RowJoin = "  ";
    private const double BlankLineGap = 11;
    private const double Tolerance = 4;
    private const char TickedBox = '';
    private const char EmptyBox = '';

    private readonly List<(double Left, int Level)> _earlier = [];
    private readonly StringBuilder _copied = new();
    private PlacedText? _row;
    private double _covered = double.NegativeInfinity;

    /// <summary>Lays out these lines, in the order given.</summary>
    public PlainTextCopy(IReadOnlyList<PlacedText> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        foreach (PlacedText line in lines)
        {
            Add(line with { Text = AsText(line.Text) });
        }

        Text = string.Join(Environment.NewLine, _copied.ToString().Split('\n').Select(each => each.TrimEnd()));
        LineCount = Text.Split(Environment.NewLine).Count(each => each.Trim().Length > 0);
    }

    /// <summary>The copied text.</summary>
    public string Text { get; }

    /// <summary>How many lines with text it holds.</summary>
    public int LineCount { get; }

    private void Add(PlacedText line)
    {
        double above = _covered;
        _covered = Math.Max(_covered, line.Bottom);

        if (line.Text.Trim().Length == 0)
        {
            return;
        }

        if (_row is not null && OnTheSameRow(_row, line))
        {
            _copied.Append(RowJoin).Append(Flattened(line.Text, string.Empty));
            _row = _row with { Right = Math.Max(_row.Right, line.Right), Bottom = Math.Max(_row.Bottom, line.Bottom) };

            return;
        }

        if (_row is not null)
        {
            _copied.Append('\n');

            if (line.Top - above > BlankLineGap)
            {
                _copied.Append('\n');
            }
        }

        int level = Level(line.Left);
        _earlier.Add((line.Left, level));
        string indent = new(' ', level * RowJoin.Length);
        _copied.Append(indent).Append(Flattened(line.Text, indent));
        _row = line;
    }

    // As in an outline: the level of the last line that started at the same margin, else one step in from the last line that
    // started further left, else none. A pane's own spacing then never turns into ragged or ever-deeper indents.
    private int Level(double left)
    {
        int same = _earlier.FindLastIndex(line => Math.Abs(line.Left - left) <= Tolerance);

        if (same >= 0)
        {
            return _earlier[same].Level;
        }

        int outer = _earlier.FindLastIndex(line => line.Left < left);

        return outer >= 0 ? _earlier[outer].Level + 1 : 0;
    }

    // Beside the row and not above its top: a chip after a label, a value after its name, but not a second box's first line.
    private static bool OnTheSameRow(PlacedText row, PlacedText line) =>
        line.Top < row.Bottom - Tolerance && line.Top >= row.Top - Tolerance && line.Left >= row.Right - Tolerance;

    // The icon font draws its glyphs from the private-use area, which means nothing as text; its two boxes say ticked or not.
    private static string AsText(string text) =>
        string.Concat(text.Select(character => character switch
        {
            TickedBox => "[x]",
            EmptyBox => "[ ]",
            >= '' and <= '' => string.Empty,
            _ => character.ToString(),
        }));

    private static string Flattened(string text, string indent) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\n" + indent, StringComparison.Ordinal);
}
