using Theseus.Model.Links;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>A piece's link lines in Properties: who handed it work, whom it hands work to, and whom it reports back to.</summary>
public sealed class PieceLinkLines
{
    private readonly LinkStatus _links;
    private readonly PieceTree _tree;
    private readonly IReadOnlyDictionary<PieceOfWork, PieceOfWork> _parents;

    /// <summary>Words the link lines of one project's pieces.</summary>
    public PieceLinkLines(LinkStatus links, PieceTree tree, IReadOnlyDictionary<PieceOfWork, PieceOfWork> parents)
    {
        _links = links;
        _tree = tree;
        _parents = parents;
    }

    /// <summary>The lines for one piece, in the order Properties lists them.</summary>
    public IReadOnlyList<string> For(PieceNode node)
    {
        PieceOfWork piece = node.Piece;
        List<string> lines = new List<string>();

        if (_parents.TryGetValue(piece, out PieceOfWork? parent))
        {
            lines.Add($"{parent.Name} hands work to this{StateWords(HandOver(parent, piece))}");
        }

        lines.AddRange(node.Children.Select(child =>
            $"Hands work to {child.Piece.Name}{StateWords(HandOver(piece, child.Piece))}"));

        if (node.ReportBack is { } mark)
        {
            lines.Add($"Reports back to {mark.ParentPiece}{StateWords(mark.State)}");
        }

        lines.AddRange(_tree.ThenWorkedOn.Where(link => link.From == piece).Select(link => $"Then worked on {link.To.Name}"));

        return lines;
    }

    private Link? HandOver(PieceOfWork from, PieceOfWork to) =>
        _links.Links.LastOrDefault(link => link.IsActive && link.Kind == LinkKind.HandsOver
                                           && string.Equals(link.From, from.CardKey, StringComparison.OrdinalIgnoreCase)
                                           && string.Equals(link.To, to.CardKey, StringComparison.OrdinalIgnoreCase));

    private string StateWords(Link? link) => link is null ? string.Empty : StateWords(_links.StateOf(link));

    // The board's own words for a link's state (LinkLine), so the view and a card's link line agree.
    private static string StateWords(LinkState state) => state switch
    {
        LinkState.Lineage => string.Empty,
        LinkState.Satisfied => ": accepted",
        LinkState.Reported => ": reported, not confirmed yet",
        LinkState.NoReportYet => ": ran since, no report yet",
        LinkState.ReportLost => ": report lost",
        LinkState.CardMissing => ": card missing",
        LinkState.Rejected => ": report rejected",
        _ => ": not accepted yet",
    };
}
