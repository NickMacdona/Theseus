namespace Theseus.App.Controls.Selection;

/// <summary>A place between two letters of a pane: which line, in reading order, and how far into it.</summary>
internal readonly record struct TextSpot(int Line, int Index) : IComparable<TextSpot>
{
    public int CompareTo(TextSpot other) => Line != other.Line ? Line.CompareTo(other.Line) : Index.CompareTo(other.Index);

    public static TextSpot Earlier(TextSpot first, TextSpot second) => first.CompareTo(second) <= 0 ? first : second;

    public static TextSpot Later(TextSpot first, TextSpot second) => first.CompareTo(second) <= 0 ? second : first;
}
