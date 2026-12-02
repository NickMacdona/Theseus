using Theseus.Model.Primitives;

namespace Theseus.Model.Workstreams;

/// <summary>Stores a <see cref="JiraKey"/> as the plain string it was before the type existed.</summary>
public sealed class JiraKeyJsonConverter : TextValueJsonConverter<JiraKey>
{
    /// <inheritdoc />
    protected override JiraKey Create(string text) => new(text);

    /// <inheritdoc />
    protected override string Text(JiraKey value) => value.Value;
}
