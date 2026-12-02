using System.Text.Json.Serialization;

namespace Theseus.Model.Sessions;

/// <summary>
/// The id Claude Code gives a session, which names its transcript and resumes it.
/// The id is a GUID, so its case carries no meaning (Nigel, 2026-12-01).
/// </summary>
[JsonConverter(typeof(SessionIdJsonConverter))]
public sealed class SessionId : IEquatable<SessionId>
{
    /// <summary>Makes the value; throws <see cref="ArgumentException"/> when the text is not one.</summary>
    public SessionId(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        Value = text;
    }

    /// <summary>The text as it was given, which is the spelling stored and shown.</summary>
    public string Value { get; }

    /// <summary>True when the two are the same value.</summary>
    public static bool operator ==(SessionId? left, SessionId? right) => left is null ? right is null : left.Equals(right);

    /// <summary>True when the two are different values.</summary>
    public static bool operator !=(SessionId? left, SessionId? right) => !(left == right);

    /// <inheritdoc />
    public bool Equals(SessionId? other) => other is not null && string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as SessionId);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    /// <inheritdoc />
    public override string ToString() => Value;
}
