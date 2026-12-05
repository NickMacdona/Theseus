using Theseus.Model.Links;

namespace Theseus.Model.Projects;

/// <summary>What the board knows that a project's file does not, read once for every project.</summary>
/// <param name="Acceptances">The owner's acceptances of specs, every project's.</param>
/// <param name="Reported">Acceptances sessions reported, waiting for the owner's confirmation.</param>
/// <param name="Cards">Every card on the board.</param>
/// <param name="Links">Every link.</param>
/// <param name="Reports">What sessions said about their stages.</param>
public sealed record ProjectBoardFacts(
    IReadOnlyList<SpecAcceptance> Acceptances,
    IReadOnlyList<ReportedAcceptance> Reported,
    IReadOnlyList<PieceCard> Cards,
    IReadOnlyList<Link> Links,
    StageReports Reports)
{
    /// <summary>A board with nothing on it.</summary>
    public static ProjectBoardFacts Empty { get; } = new([], [], [], [], StageReports.None);
}
