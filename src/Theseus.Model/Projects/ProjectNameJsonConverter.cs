using Theseus.Model.Primitives;

namespace Theseus.Model.Projects;

/// <summary>Stores a <see cref="ProjectName"/> as the plain string it was before the type existed.</summary>
public sealed class ProjectNameJsonConverter : TextValueJsonConverter<ProjectName>
{
    /// <inheritdoc />
    protected override ProjectName Create(string text) => new(text);

    /// <inheritdoc />
    protected override string Text(ProjectName value) => value.Value;
}
