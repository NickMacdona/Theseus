using System.Text.Json.Serialization;

namespace Theseus.Model.Locks;

/// <summary>
/// The token that proves who holds or waits for a lock, given when the request is queued.
/// A token is a secret handed back exactly, so it matches only exactly (Nigel, 2026-12-01).
/// </summary>
[JsonConverter(typeof(LockTokenJsonConverter))]
public sealed class LockToken : IEquatable<LockToken>
{
    /// <summary>Makes the value; throws <see cref="ArgumentException"/> when the text is not one.</summary>
    public LockToken(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        Value = text;
    }

    /// <summary>The text as it was given, which is the spelling stored and shown.</summary>
    public string Value { get; }

    /// <summary>True when the two are the same value.</summary>
    public static bool operator ==(LockToken? left, LockToken? right) => left is null ? right is null : left.Equals(right);

    /// <summary>True when the two are different values.</summary>
    public static bool operator !=(LockToken? left, LockToken? right) => !(left == right);

    /// <inheritdoc />
    public bool Equals(LockToken? other) => other is not null && string.Equals(Value, other.Value, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as LockToken);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);

    /// <inheritdoc />
    public override string ToString() => Value;
}
