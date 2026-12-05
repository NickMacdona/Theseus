namespace Theseus.Model.Projects.UseCases;

/// <summary>A project as the board shows it at this moment: what its Start and Stop would do and which cards are its.</summary>
/// <param name="Name">Its name: its project home folder's name.</param>
/// <param name="Title">Its title.</param>
/// <param name="StartPlan">What its Start would start, or null when it has nothing to start.</param>
/// <param name="StopPlan">What its Stop would ask, or null when it has nothing to stop.</param>
/// <param name="MemberKeys">The keys of the cards its pieces of work name.</param>
/// <param name="IsStopped">Whether it has a run state kept from a Stop.</param>
public sealed record ProjectOnBoard(
    string Name,
    string Title,
    ProjectStart? StartPlan,
    ProjectStop? StopPlan,
    IReadOnlyList<string> MemberKeys,
    bool IsStopped);
