namespace Theseus.Model.Method;

/// <summary>A part of a Markdown file under one heading of a given level.</summary>
/// <param name="Heading">The heading's text, empty for what comes before the first heading.</param>
/// <param name="Body">The text under it, up to the next heading of its level or above.</param>
/// <param name="Line">The heading's line, or 1 for what comes before it.</param>
/// <param name="BodyLine">The body's first line.</param>
public sealed record MarkdownSection(string Heading, string Body, int Line, int BodyLine);
