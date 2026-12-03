using Theseus.Model.Links;

namespace Theseus.Model.Projects;

/// <summary>
/// A project's pieces of work as a tree: time runs down the page, and work handed on sits under the piece that handed
/// it on. Links join
/// cards: the child end is the To card's current piece, the parent end the piece <see cref="PieceHandOvers"/> resolves.
/// </summary>
public sealed class PieceTree
{
    private PieceTree(IReadOnlyList<PieceNode> roots, IReadOnlyList<ThenWorkedOnLink> thenWorkedOn, IReadOnlyList<PieceRound> rounds)
    {
        Roots = roots;
        ThenWorkedOn = thenWorkedOn;
        Rounds = rounds;
    }

    /// <summary>The pieces with no parent in the project, in file order.</summary>
    public IReadOnlyList<PieceNode> Roots { get; }

    /// <summary>The project's rounds in order, each with the roots of its pieces (1.1f C10, C14).</summary>
    public IReadOnlyList<PieceRound> Rounds { get; }

    /// <summary>Each piece joined to the next row of the same workstream, in file order.</summary>
    public IReadOnlyList<ThenWorkedOnLink> ThenWorkedOn { get; }

    /// <summary>Every node, depth first from the roots.</summary>
    public IEnumerable<PieceNode> All => Roots.SelectMany(Flatten);

    /// <summary>
    /// Places each piece under the piece that handed it work: the one its hand-over's <see cref="Link.ParentPiece"/>
    /// names, else its From card's piece in the child's round (1.1f D16, G8; replacing 1.1d AC 11). A child sits under a
    /// parent of its own round only; one handed on across rounds starts its own round's tree. A second parent is
    /// ignored, and a cycle is broken at its piece met first in file order, as <see cref="ChainRoots"/> stops at the card
    /// it has met.
    /// </summary>
    /// <param name="pieces">The project's pieces, as <see cref="PiecesOfWork.Build"/> gave them.</param>
    /// <param name="links">The links read against the board.</param>
    /// <param name="rounds">The project's rounds; one "Round 1" when null.</param>
    public static PieceTree Build(IReadOnlyList<PieceOfWork> pieces, LinkStatus links, IReadOnlyList<ProjectRound>? rounds = null)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        ArgumentNullException.ThrowIfNull(links);

        Dictionary<string, int> currentOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < pieces.Count; index++)
        {
            if (pieces[index].IsCurrentPiece)
            {
                currentOf[pieces[index].CardKey] = index;
            }
        }

        Dictionary<int, int> parentOf = new Dictionary<int, int>();
        Dictionary<int, int> handedBy = new Dictionary<int, int>();

        foreach ((int parent, int child) in PieceHandOvers.Resolve(pieces, piece => piece.CardKey, piece => piece.Name,
                     piece => piece.IsCurrentPiece, piece => piece.IsListed ? piece.Round : null, links.Links))
        {
            handedBy.TryAdd(child, parent);

            if (pieces[parent].Round == pieces[child].Round)
            {
                parentOf.TryAdd(child, parent);
            }
        }

        BreakCycles(pieces.Count, parentOf);

        Dictionary<int, List<int>> childrenOf = parentOf.GroupBy(pair => pair.Value)
            .ToDictionary(group => group.Key, group => group.Select(pair => pair.Key).Order().ToList());
        Dictionary<string, ReportBackMark> marks = Marks(pieces, currentOf, handedBy, links);

        PieceNode Node(int index) => new(pieces[index],
            [.. childrenOf.GetValueOrDefault(index, []).Select(Node)],
            pieces[index].IsCurrentPiece ? marks.GetValueOrDefault(pieces[index].CardKey) : null);

        List<PieceNode> roots = Enumerable.Range(0, pieces.Count).Where(index => !parentOf.ContainsKey(index)).Select(Node).ToList();
        List<PieceRound> byRound = (rounds is { Count: > 0 } ? rounds : [ProjectRound.Implicit(null)])
            .Select(round => new PieceRound(round, [.. roots.Where(root => root.Piece.Round == round.Number)]))
            .ToList();

        return new PieceTree(roots, ThenWorkedOnLinks(pieces), byRound);
    }

    /// <summary>
    /// The links that place one piece under another: hand-overs still standing. <see cref="PiecesOfWork"/> makes
    /// unlisted pieces from the same set.
    /// </summary>
    internal static IEnumerable<Link> HandOvers(IEnumerable<Link> links) =>
        links.Where(link => link.IsActive && link.Kind == LinkKind.HandsOver);

    private static void BreakCycles(int count, Dictionary<int, int> parentOf)
    {
        for (int index = 0; index < count; index++)
        {
            HashSet<int> seen = new HashSet<int> { index };
            int at = index;

            while (parentOf.TryGetValue(at, out int parent))
            {
                if (parent == index)
                {
                    parentOf.Remove(index);

                    break;
                }

                if (!seen.Add(parent))
                {
                    break;
                }

                at = parent;
            }
        }
    }

    // A report goes back to the piece that handed the work on, not to whatever its card works on now.
    private static Dictionary<string, ReportBackMark> Marks(IReadOnlyList<PieceOfWork> pieces, Dictionary<string, int> currentOf,
        Dictionary<int, int> handedBy, LinkStatus links)
    {
        Dictionary<string, ReportBackMark> marks = new Dictionary<string, ReportBackMark>(StringComparer.OrdinalIgnoreCase);

        foreach (Link? link in links.Links.Where(link => link.Kind == LinkKind.ReportsBack))
        {
            LinkState state = links.StateOf(link);

            if (!currentOf.TryGetValue(link.From, out int child) || !currentOf.TryGetValue(link.To, out int parent)
                || state == LinkState.CardMissing)
            {
                continue;
            }

            if (handedBy.TryGetValue(child, out int handing)
                && string.Equals(pieces[handing].CardKey, link.To, StringComparison.OrdinalIgnoreCase))
            {
                parent = handing;
            }

            marks.TryAdd(link.From, new ReportBackMark(pieces[parent].Title, state));
        }

        return marks;
    }

    private static List<ThenWorkedOnLink> ThenWorkedOnLinks(IReadOnlyList<PieceOfWork> pieces)
    {
        Dictionary<string, PieceOfWork> last = new Dictionary<string, PieceOfWork>(StringComparer.OrdinalIgnoreCase);
        List<ThenWorkedOnLink> links = new List<ThenWorkedOnLink>();

        foreach (PieceOfWork? piece in pieces.Where(piece => piece.IsListed))
        {
            if (last.TryGetValue(piece.CardKey, out PieceOfWork? earlier))
            {
                links.Add(new ThenWorkedOnLink(earlier, piece));
            }

            last[piece.CardKey] = piece;
        }

        return links;
    }

    private static IEnumerable<PieceNode> Flatten(PieceNode node) => node.Children.SelectMany(Flatten).Prepend(node);
}
