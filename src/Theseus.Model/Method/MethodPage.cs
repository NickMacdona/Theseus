namespace Theseus.Model.Method;

/// <summary>One page of the Method screen.</summary>
/// <param name="Id">Its address, as a <c>theseus-method:</c> link names it, such as <c>pipeline/feature</c>.</param>
/// <param name="Title">Its title in the list of parts.</param>
/// <param name="Depth">How far it is indented in that list: 0 for a part, 1 for a part of a part.</param>
/// <param name="Markdown">What it shows.</param>
/// <param name="Source">The file or folder it is read from; null for what comes from Theseus itself.</param>
public sealed record MethodPage(string Id, string Title, int Depth, string Markdown, MethodSource? Source)
{
    /// <summary>The scheme of a link to another page of the screen.</summary>
    public const string Scheme = "theseus-method";

    /// <summary>The scheme of a link to a method file the screen has no page for.</summary>
    public const string FileScheme = "theseus-file";

    /// <summary>A link to this page.</summary>
    public string Link => $"{Scheme}:{Id}";
}
