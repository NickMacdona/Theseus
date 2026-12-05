using Theseus.Model.Links;

namespace Theseus.Model.Projects;

/// <summary>
/// Which piece handed work to which (1.1f D15, D16): a hand-over's parent is the From card's piece its
/// <see cref="Link.ParentPiece"/> names; its child is the To card's current piece. A link older than ParentPiece names
/// none, and takes the From card's current piece when that is in the child's round, else its last piece in that round;
/// in a one-round project that is where 1.1d placed it (decision G8, refining D6, which assumed every old link was made in
/// round 1). A link whose parent piece is not in this project places nothing here.
/// </summary>
internal static class PieceHandOvers
{
    /// <summary>Each standing hand-over as parent and child indexes into <paramref name="pieces"/>; a child's first wins.</summary>
    /// <param name="pieces">The pieces, in file order.</param>
    /// <param name="cardOf">A piece's card key.</param>
    /// <param name="nameOf">A piece's name.</param>
    /// <param name="isCurrent">Whether a piece is its card's current piece.</param>
    /// <param name="roundOf">A piece's round, or null when it has none of its own (a piece no project file lists).</param>
    /// <param name="links">The links.</param>
    public static List<(int Parent, int Child)> Resolve<T>(IReadOnlyList<T> pieces, Func<T, string> cardOf, Func<T, string> nameOf,
        Func<T, bool> isCurrent, Func<T, int?> roundOf, IEnumerable<Link> links)
    {
        List<(int Parent, int Child)> resolved = new List<(int Parent, int Child)>();
        HashSet<int> placed = new HashSet<int>();

        foreach (Link link in PieceTree.HandOvers(links))
        {
            int child = IndexOf(pieces, index => Same(cardOf(pieces[index]), link.To) && isCurrent(pieces[index]));

            if (child < 0)
            {
                continue;
            }

            int parent = ParentOf(pieces, cardOf, nameOf, isCurrent, roundOf, roundOf(pieces[child]), link);

            if (parent >= 0 && parent != child && placed.Add(child))
            {
                resolved.Add((parent, child));
            }
        }

        return resolved;
    }

    private static int ParentOf<T>(IReadOnlyList<T> pieces, Func<T, string> cardOf, Func<T, string> nameOf, Func<T, bool> isCurrent,
        Func<T, int?> roundOf, int? childRound, Link link)
    {
        bool From(int index) => Same(cardOf(pieces[index]), link.From);

        if (link.ParentPiece is { } named)
        {
            return IndexOf(pieces, index => From(index) && Same(nameOf(pieces[index]), named));
        }

        int current = LastIndexOf(pieces, index => From(index) && isCurrent(pieces[index]));

        if (current >= 0 && (childRound is null || roundOf(pieces[current]) == childRound))
        {
            return current;
        }

        int inRound = childRound is null ? -1 : LastIndexOf(pieces, index => From(index) && roundOf(pieces[index]) == childRound);

        if (inRound >= 0)
        {
            return inRound;
        }

        return current >= 0 ? current : IndexOf(pieces, From);
    }

    private static int IndexOf<T>(IReadOnlyList<T> pieces, Func<int, bool> matches)
    {
        for (int index = 0; index < pieces.Count; index++)
        {
            if (matches(index))
            {
                return index;
            }
        }

        return -1;
    }

    private static int LastIndexOf<T>(IReadOnlyList<T> pieces, Func<int, bool> matches)
    {
        for (int index = pieces.Count - 1; index >= 0; index--)
        {
            if (matches(index))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
