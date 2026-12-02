using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Theseus.Model.Workstreams;

/// <summary>
/// An issue key in a tracker, such as <c>ABC-123</c>: a project prefix, a hyphen and a number.
/// Keys typed in either case name one issue, as the tracker treats them (Nigel, 2026-12-01).
/// </summary>
[JsonConverter(typeof(JiraKeyJsonConverter))]
public sealed partial class JiraKey : IEquatable<JiraKey>
{
    /// <summary>Makes the value; throws <see cref="ArgumentException"/> when the text is not one.</summary>
    public JiraKey(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        if (!Shape().IsMatch(text))
        {
            throw new ArgumentException($"'{text}' is not an issue key such as ABC-123.", nameof(text));
        }

        Value = text;
    }

    /// <summary>The text as it was given, which is the spelling stored and shown.</summary>
    public string Value { get; }

    /// <summary>True when the two are the same value.</summary>
    public static bool operator ==(JiraKey? left, JiraKey? right) => left is null ? right is null : left.Equals(right);

    /// <summary>True when the two are different values.</summary>
    public static bool operator !=(JiraKey? left, JiraKey? right) => !(left == right);

    /// <inheritdoc />
    public bool Equals(JiraKey? other) => other is not null && string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as JiraKey);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    /// <inheritdoc />
    public override string ToString() => Value;

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9]+-[0-9]+$")]
    private static partial Regex Shape();
}
