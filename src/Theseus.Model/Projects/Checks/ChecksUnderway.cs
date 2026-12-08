namespace Theseus.Model.Projects;

/// <summary>
/// What Theseus is checking itself, said apart from Waits for you since it asks nothing: the pieces whose pass of review
/// and tests is running. A stalled pass is in Waits for you instead, and a held or leftover pass nowhere.
/// </summary>
/// <param name="Pieces">A project's pieces of work.</param>
public sealed record ChecksUnderway(IReadOnlyList<PieceOfWork> Pieces)
{
    /// <summary>"Reviewing and testing a, b.", or nothing when no pass runs.</summary>
    public IReadOnlyList<string> Lines =>
        Pieces.Where(piece => piece.Checks.IsUnderway && !piece.HasLeftoverChecks && piece.ChecksHeldBecause is null && piece.ChecksStalledBecause is null)
            .Select(piece => piece.Name).ToList() is [_, ..] names
            ? [$"Reviewing and testing {string.Join(", ", names)}."]
            : [];
}
