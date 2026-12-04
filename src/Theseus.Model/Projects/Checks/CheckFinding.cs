namespace Theseus.Model.Projects;

/// <summary>One thing a reviewer found to fix.</summary>
/// <param name="Id">Its pass and place, such as "2.3", by which a later reviewer says it is fixed.</param>
/// <param name="Kind">What it is about.</param>
/// <param name="Text">The reviewer's comment, in full.</param>
public sealed record CheckFinding(string Id, FindingKind Kind, string Text);
