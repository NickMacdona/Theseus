using Theseus.Model.Links;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>What a project view is drawn from: the project as read, its pieces, the links, the tabs, its overview and its lead.</summary>
internal sealed record ProjectViewSource(ProjectFileReading Reading, IReadOnlyList<PieceOfWork> Pieces, LinkStatus Links,
    IReadOnlyList<ProjectTabViewModel> Tabs, ProjectOverview Overview, string? Lead)
{
    public ProjectFile File => Reading.File ?? throw new ArgumentException("Only a readable project has a view.", nameof(Reading));
}
