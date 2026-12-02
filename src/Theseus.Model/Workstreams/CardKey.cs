using System.Text.Json.Serialization;

namespace Theseus.Model.Workstreams;

/// <summary>
/// A card's key: the name of its plan file, and the identity that ties a card, its plan and its sidecars together.
/// Two spellings that differ only in case are one card, as every comparison of keys has treated them (Nigel, 2026-12-01).
/// </summary>
[JsonConverter(typeof(CardKeyJsonConverter))]
public sealed class CardKey : IEquatable<CardKey>
{
    /// <summary>Makes the value; throws <see cref="ArgumentException"/> when the text is not one.</summary>
    public CardKey(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        Value = text;
    }

    /// <summary>The text as it was given, which is the spelling stored and shown.</summary>
    public string Value { get; }

    /// <summary>True when the two are the same value.</summary>
    public static bool operator ==(CardKey? left, CardKey? right) => left is null ? right is null : left.Equals(right);

    /// <summary>True when the two are different values.</summary>
    public static bool operator !=(CardKey? left, CardKey? right) => !(left == right);

    /// <inheritdoc />
    public bool Equals(CardKey? other) => other is not null && string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as CardKey);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    /// <inheritdoc />
    public override string ToString() => Value;
}
