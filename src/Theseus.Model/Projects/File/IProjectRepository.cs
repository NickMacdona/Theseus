namespace Theseus.Model.Projects;

/// <summary>The projects in a projects folder: each home's project file and its workstreams' records.</summary>
public interface IProjectRepository
{
    /// <summary>
    /// Every project in a projects folder, in name order; a folder or file that cannot be read is listed as unreadable
    /// with its reason, never left out. None when no folder is set.
    /// </summary>
    IReadOnlyList<ProjectFileReading> ReadAll(string? projectsFolder);

    /// <summary>One project, by its home folder's name; null when that folder no longer holds a project file.</summary>
    ProjectFileReading? Read(string projectsFolder, string name);

    /// <summary>Whether the project file on disk is still the text read, so an edit now would not be refused.</summary>
    bool IsCurrent(ProjectFileReading reading);

    /// <summary>
    /// Applies an edit to the project file and returns the new text. Refused with
    /// <see cref="ProjectEditRefusedException"/> when the file no longer holds the text read, checked again just before it
    /// is replaced, so a hand edit or a session's write is never overwritten.
    /// </summary>
    string Apply(ProjectFileReading reading, Func<string, string> edit);
}
