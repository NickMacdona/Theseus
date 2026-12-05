using Theseus.Model.Primitives;

namespace Theseus.Model.Sessions;

/// <summary>Stores a <see cref="SessionId"/> as the plain string it was before the type existed.</summary>
public sealed class SessionIdJsonConverter : TextValueJsonConverter<SessionId>
{
    /// <inheritdoc />
    protected override SessionId Create(string text) => new(text);

    /// <inheritdoc />
    protected override string Text(SessionId value) => value.Value;
}
