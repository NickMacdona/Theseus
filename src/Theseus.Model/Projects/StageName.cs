using System.Text.Json.Serialization;

namespace Theseus.Model.Projects;

/// <summary>
/// The name of a stage of a piece of work's pipeline, such as Research, Build or Review.
/// A stage named in any case is the same stage, as sessions and the project file have always been read (Nigel, 2026-12-01).
/// </summary>
[JsonConverter(typeof(StageNameJsonConverter))]
public sealed class StageName : IEquatable<StageName>
{
    /// <summary>Makes the value; throws <see cref="ArgumentException"/> when the text is not one.</summary>
    public StageName(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        Value = text;
    }

    /// <summary>The text as it was given, which is the spelling stored and shown.</summary>
    public string Value { get; }

    /// <summary>True when the two are the same value.</summary>
    public static bool operator ==(StageName? left, StageName? right) => left is null ? right is null : left.Equals(right);

    /// <summary>True when the two are different values.</summary>
    public static bool operator !=(StageName? left, StageName? right) => !(left == right);

    /// <inheritdoc />
    public bool Equals(StageName? other) => other is not null && string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as StageName);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    /// <inheritdoc />
    public override string ToString() => Value;
}
