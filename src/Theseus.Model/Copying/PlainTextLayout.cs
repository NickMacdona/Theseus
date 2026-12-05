using System.Text;

namespace Theseus.Model.Copying;

/// <summary>
/// Turns the text a pane shows, in reading order, into the plain text a copy puts on the clipboard: text on one row is
/// joined by two spaces, a gap between blocks is a blank line, each indent step is two spaces, and icons are left out.
/// </summary>
public static class PlainTextLayout
{
    private const string RowJoin = "  ";
    private const double BlankLineGap = 11;
    private const double Tolerance = 4;

    /// <summary>The plain text for these lines, in the order given.</summary>
    public static string Compose(IReadOnlyList<PlacedText> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        List<(double Left, int Level)> earlier = [];
        StringBuilder copied = new();
        PlacedText? row = null;
        double covered = double.NegativeInfinity;

        foreach (PlacedText line in lines.Select(each => each with { Text = WithoutIcons(each.Text) }))
        {
            double above = covered;
            covered = Math.Max(covered, line.Bottom);

            if (line.Text.Trim().Length == 0)
            {
                continue;
            }

            if (row is not null && OnTheSameRow(row, line))
            {
                copied.Append(RowJoin).Append(Flattened(line.Text, string.Empty));
                row = row with { Right = Math.Max(row.Right, line.Right), Bottom = Math.Max(row.Bottom, line.Bottom) };

                continue;
            }

            if (row is not null)
            {
                copied.Append('\n');

                if (line.Top - above > BlankLineGap)
                {
                    copied.Append('\n');
                }
            }

            int level = Level(earlier, line.Left);
            earlier.Add((line.Left, level));
            string indent = new(' ', level * RowJoin.Length);
            copied.Append(indent).Append(Flattened(line.Text, indent));
            row = line;
        }

        return string.Join(Environment.NewLine, copied.ToString().Split('\n').Select(each => each.TrimEnd()));
    }

    /// <summary>How many lines with text a copy holds.</summary>
    public static int LineCount(string copied)
    {
        ArgumentNullException.ThrowIfNull(copied);

        return copied.Split('\n').Count(line => line.Trim().Length > 0);
    }

    // The icon font draws its glyphs from the private-use area, which means nothing as text.
    private static string WithoutIcons(string text) => new([.. text.Where(character => character is < '' or > '')]);

    // Beside the row and not above its top: a chip after a label, a value after its name, but not a second box's first line.
    private static bool OnTheSameRow(PlacedText row, PlacedText line) =>
        line.Top < row.Bottom - Tolerance && line.Top >= row.Top - Tolerance && line.Left >= row.Right - Tolerance;

    // As in an outline: the level of the last line that started at the same margin, else one step in from the last line that
    // started further left, else none. A pane's own spacing then never turns into ragged or ever-deeper indents.
    private static int Level(List<(double Left, int Level)> earlier, double left)
    {
        int same = earlier.FindLastIndex(line => Math.Abs(line.Left - left) <= Tolerance);

        if (same >= 0)
        {
            return earlier[same].Level;
        }

        int outer = earlier.FindLastIndex(line => line.Left < left);

        return outer >= 0 ? earlier[outer].Level + 1 : 0;
    }

    private static string Flattened(string text, string indent) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\n" + indent, StringComparison.Ordinal);
}
