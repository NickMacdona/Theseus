using System.IO;
using Theseus.Model.Links;

namespace Theseus.App.ViewModels;

/// <summary>
/// What a project's holdout convention is found from, taken from the board on the window's thread so the finding, which
/// walks folders and may read every record, can run off it.
/// </summary>
/// <param name="ProjectText">The project's project.md, or null.</param>
/// <param name="ProjectFolder">The project's home folder, whose records are read when nothing else finds the clone.</param>
/// <param name="CardFolders">The folders the project's building cards work in.</param>
/// <param name="WorktreesFolder">The worktrees folder from Options, or empty.</param>
/// <param name="KnownClone">The home clone found before, kept while it is still there.</param>
public sealed record HoldoutConventionInput(
    string? ProjectText,
    string? ProjectFolder,
    IReadOnlyList<string> CardFolders,
    string WorktreesFolder,
    string? KnownClone)
{
    /// <summary>The project's convention: the kept clone while it is still there, else found again.</summary>
    public HoldoutConventionFound Find()
    {
        if (KnownClone is { } known && Directory.Exists(known)
            && string.Equals(Path.GetFileName(known), HomeRepo.NameIn(ProjectText), StringComparison.OrdinalIgnoreCase))
        {
            return new HoldoutConventionFound(new HoldoutConvention(known, HomeRepo.RecordedHoldoutIn(ProjectText)), FoundBy: null);
        }

        HoldoutConvention convention = HoldoutConvention.For(ProjectText, CardFolders, WorktreesFolder, () => RecordTexts(ProjectFolder), out string foundBy);

        return new HoldoutConventionFound(convention, foundBy);
    }

    // The project's records beside project.md: the Markdown files in each piece's folder under work.
    private static IEnumerable<string> RecordTexts(string? projectFolder)
    {
        string? work = projectFolder is null ? null : Path.Combine(projectFolder, "work");

        if (work is null || !Directory.Exists(work))
        {
            yield break;
        }

        foreach (string? file in Directory.EnumerateDirectories(work).SelectMany(piece => Directory.EnumerateFiles(piece, "*.md")))
        {
            string text;

            try
            {
                text = File.ReadAllText(file);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            yield return text;
        }
    }
}
