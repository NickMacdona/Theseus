using System.Text.Json.Serialization;

namespace Theseus.Model.Runs;

/// <summary>
/// The id of one run, from its launch to its end in both logs. Runs have been keyed by a GUID since the run log began,
/// and the GUID is kept, so a run's id is the same in old records and new (Nigel, 2026-12-01).
/// </summary>
[JsonConverter(typeof(RunIdJsonConverter))]
public sealed class RunId : IEquatable<RunId>
{
    /// <summary>Wraps an existing run's GUID; throws <see cref="ArgumentException"/> for the empty GUID.</summary>
    public RunId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("A run id cannot be the empty GUID.", nameof(value));
        }

        Value = value;
    }

    /// <summary>Reads a run id from its stored text; throws <see cref="ArgumentException"/> when the text is not a GUID.</summary>
    public RunId(string text)
        : this(Guid.TryParse(text, out Guid value) ? value : throw new ArgumentException($"'{text}' is not a run id.", nameof(text)))
    {
    }

    /// <summary>The GUID the run logs hold.</summary>
    public Guid Value { get; }

    /// <summary>True when the two are the same run.</summary>
    public static bool operator ==(RunId? left, RunId? right) => left is null ? right is null : left.Equals(right);

    /// <summary>True when the two are different runs.</summary>
    public static bool operator !=(RunId? left, RunId? right) => !(left == right);

    /// <inheritdoc />
    public bool Equals(RunId? other) => other is not null && Value == other.Value;

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as RunId);

    /// <inheritdoc />
    public override int GetHashCode() => Value.GetHashCode();

    /// <summary>The GUID in the form the run logs write it.</summary>
    public override string ToString() => Value.ToString("D");
}
