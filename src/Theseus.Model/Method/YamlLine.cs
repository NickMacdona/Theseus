namespace Theseus.Model.Method;

/// <summary>A line of a YAML file as the reader sees it.</summary>
/// <param name="Number">Its number, from 1.</param>
/// <param name="Indent">The spaces before its text.</param>
/// <param name="Content">Its text, without the indent.</param>
internal sealed record YamlLine(int Number, int Indent, string Content)
{
    /// <summary>Whether it is blank or only a comment, and so holds nothing outside a block of text.</summary>
    public bool IsEmpty => Content.Length == 0 || Content.StartsWith('#');

    /// <summary>Whether it is an item of a list.</summary>
    public bool IsItem => Content == "-" || Content.StartsWith("- ", StringComparison.Ordinal);
}
