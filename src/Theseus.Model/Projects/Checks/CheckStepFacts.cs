namespace Theseus.Model.Projects;

/// <summary>A coding step as its review and tests need it.</summary>
/// <param name="Builder">The building card's key.</param>
/// <param name="Title">The building card's title.</param>
/// <param name="Slug">The step's slug, by which scenarios name it.</param>
/// <param name="RecordsFolder">The step's folder in the project home.</param>
/// <param name="BaseBranch">The project's primary branch, which the step's branch was made from; empty when none is named.</param>
/// <param name="HoldoutFolder">The project's holdout folder, or empty when it has none that can be read.</param>
/// <param name="Now">The time now.</param>
/// <param name="Worktree">
/// The folder where the step's branch is checked out, its own worktree, where its check cards run; empty when it has none,
/// and its building card's folder is used.
/// </param>
public sealed record CheckStepFacts(
    string Builder,
    string Title,
    string Slug,
    string RecordsFolder,
    string BaseBranch,
    string HoldoutFolder,
    DateTimeOffset Now,
    string Worktree = "");
