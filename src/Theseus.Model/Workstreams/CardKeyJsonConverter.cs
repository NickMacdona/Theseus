using Theseus.Model.Primitives;

namespace Theseus.Model.Workstreams;

/// <summary>Stores a <see cref="CardKey"/> as the plain string it was before the type existed.</summary>
public sealed class CardKeyJsonConverter : TextValueJsonConverter<CardKey>
{
    /// <inheritdoc />
    protected override CardKey Create(string text) => new(text);

    /// <inheritdoc />
    protected override string Text(CardKey value) => value.Value;
}
