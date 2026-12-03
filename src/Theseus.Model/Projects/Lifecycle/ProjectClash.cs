namespace Theseus.Model.Projects;

/// <summary>A card two or more projects' tables name: it shows in the first by name until the owner keeps it in one.</summary>
/// <param name="CardKey">The card's key.</param>
/// <param name="Projects">The projects that name it, by name; it shows in the first.</param>
public sealed record ProjectClash(string CardKey, IReadOnlyList<string> Projects)
{
    /// <summary>The project it shows in until the owner chooses.</summary>
    public string ShownIn => Projects[0];

    /// <summary>Whether the project is one of those that name the card.</summary>
    public bool Concerns(string project) => Projects.Contains(project, StringComparer.OrdinalIgnoreCase);

    /// <summary>The projects whose rows naming the card go when the owner keeps it in <paramref name="kept"/>; none when no such project names it.</summary>
    public IReadOnlyList<string> LeftBy(string kept) => Concerns(kept)
        ? [.. Projects.Where(project => !string.Equals(project, kept, StringComparison.OrdinalIgnoreCase))]
        : [];
}
