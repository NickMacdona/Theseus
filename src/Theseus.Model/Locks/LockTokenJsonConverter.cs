using Theseus.Model.Primitives;

namespace Theseus.Model.Locks;

/// <summary>Stores a <see cref="LockToken"/> as the plain string it was before the type existed.</summary>
public sealed class LockTokenJsonConverter : TextValueJsonConverter<LockToken>
{
    /// <inheritdoc />
    protected override LockToken Create(string text) => new(text);

    /// <inheritdoc />
    protected override string Text(LockToken value) => value.Value;
}
