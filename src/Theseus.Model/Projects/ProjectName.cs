using System.Text.Json.Serialization;

namespace Theseus.Model.Projects;

/// <summary>
/// A project's name: the name of its folder under the projects folder, and of its project file's heading.
/// Two spellings that differ only in case are one project, as Windows folder names are (Nigel, 2026-12-01).
/// </summary>
[JsonConverter(typeof(ProjectNameJsonConverter))]
public sealed class ProjectName : IEquatable<ProjectName>
{
    /// <summary>Makes the value; throws <see cref="ArgumentException"/> when the text is not one.</summary>
    public ProjectName(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        Value = text;
    }

    /// <summary>The text as it was given, which is the spelling stored and shown.</summary>
    public string Value { get; }

    /// <summary>True when the two are the same value.</summary>
    public static bool operator ==(ProjectName? left, ProjectName? right) => left is null ? right is null : left.Equals(right);

    /// <summary>True when the two are different values.</summary>
    public static bool operator !=(ProjectName? left, ProjectName? right) => !(left == right);

    /// <inheritdoc />
    public bool Equals(ProjectName? other) => other is not null && string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as ProjectName);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    /// <inheritdoc />
    public override string ToString() => Value;
}
