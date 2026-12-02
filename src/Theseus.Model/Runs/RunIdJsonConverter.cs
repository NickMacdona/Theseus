using Theseus.Model.Primitives;

namespace Theseus.Model.Runs;

/// <summary>Stores a <see cref="RunId"/> as the GUID string the run logs held before the type existed.</summary>
public sealed class RunIdJsonConverter : TextValueJsonConverter<RunId>
{
    /// <inheritdoc />
    protected override RunId Create(string text) => new(text);

    /// <inheritdoc />
    protected override string Text(RunId value) => value.ToString();
}
