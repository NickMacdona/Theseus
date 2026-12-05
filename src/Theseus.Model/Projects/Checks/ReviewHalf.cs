namespace Theseus.Model.Projects;

/// <summary>What the Review card reported for one pass.</summary>
/// <param name="Card">The Review card's key.</param>
/// <param name="Commit">The commit it reviewed.</param>
/// <param name="Findings">What it found to fix in this pass.</param>
/// <param name="Fixed">The ids of earlier findings it saw fixed.</param>
/// <param name="Comments">Its comments, in full.</param>
/// <param name="AtUtc">When it reported.</param>
public sealed record ReviewHalf(
    string Card,
    string Commit,
    IReadOnlyList<CheckFinding> Findings,
    IReadOnlyList<string> Fixed,
    string Comments,
    DateTimeOffset AtUtc);
