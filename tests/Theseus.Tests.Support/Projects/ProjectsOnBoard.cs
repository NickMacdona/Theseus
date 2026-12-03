using Theseus.Model.Projects;
using Theseus.Model.Projects.UseCases;

namespace Theseus.Tests.Projects;

/// <summary>A project as the board fills its card on a refresh, for the start, stop and close tests.</summary>
public static class ProjectsOnBoard
{
    public static ProjectOnBoard Of(string name, string title, IReadOnlyList<PieceOfWork> pieces, IReadOnlyList<string>? runState = null) =>
        new(name, title, ProjectStart.For(title, pieces, runState), ProjectStop.For(title, pieces),
            [.. pieces.Select(piece => piece.CardKey).Distinct(StringComparer.OrdinalIgnoreCase)], runState is not null);
}
