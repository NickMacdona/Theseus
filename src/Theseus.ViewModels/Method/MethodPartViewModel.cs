using Theseus.Model.Method;

namespace Theseus.ViewModels.Method;

/// <summary>One part of the method in the Method window's list, and the page it opens.</summary>
/// <param name="page">The page.</param>
public sealed class MethodPartViewModel(MethodPage page)
{
    /// <summary>The page's address.</summary>
    public string Id => page.Id;

    /// <summary>Its title in the list.</summary>
    public string Title => page.Title;

    /// <summary>Its indent in the list, as a margin.</summary>
    public string Indent => page.Depth == 0 ? "0" : "16,0,0,0";

    /// <summary>What the page shows, as Markdown.</summary>
    public string Markdown => page.Markdown;

    /// <summary>The file or folder it is read from, under the method folder; null for what Theseus itself says.</summary>
    public string? SourcePath => page.Source?.Path;

    /// <summary>The header's line naming its file, or what it comes from.</summary>
    public string FromText => page.Source is { } source ? $"From: {source.Path}" : "From: Theseus itself, not a method file";
}
