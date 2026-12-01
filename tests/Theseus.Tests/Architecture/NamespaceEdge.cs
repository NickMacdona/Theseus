namespace Theseus.Tests.Architecture;

/// <summary>One namespace referring to another, written in the allow-list as <c>From -&gt; To</c>.</summary>
public sealed record NamespaceEdge(string From, string To) : IComparable<NamespaceEdge>
{
    /// <summary>Reads a line of the allow-list.</summary>
    public static NamespaceEdge Parse(string line)
    {
        string[] parts = line.Split("->", 2, StringSplitOptions.TrimEntries);

        return parts.Length == 2 && parts[0].Length > 0 && parts[1].Length > 0
            ? new NamespaceEdge(parts[0], parts[1])
            : throw new FormatException($"'{line}' is not 'From -> To'");
    }

    /// <inheritdoc />
    public int CompareTo(NamespaceEdge? other) =>
        other is null ? 1 : string.CompareOrdinal(ToString(), other.ToString());

    /// <inheritdoc />
    public override string ToString() => $"{From} -> {To}";
}
