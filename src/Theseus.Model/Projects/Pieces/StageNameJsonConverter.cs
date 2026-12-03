using Theseus.Model.Primitives;

namespace Theseus.Model.Projects;

/// <summary>Stores a <see cref="StageName"/> as the plain string it was before the type existed.</summary>
public sealed class StageNameJsonConverter : TextValueJsonConverter<StageName>
{
    /// <inheritdoc />
    protected override StageName Create(string text) => new(text);

    /// <inheritdoc />
    protected override string Text(StageName value) => value.Value;
}
