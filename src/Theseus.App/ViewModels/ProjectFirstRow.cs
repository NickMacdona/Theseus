using System.IO;
using Theseus.Model.Projects;

namespace Theseus.App.ViewModels;

/// <summary>Writes a card as the first row of a new project's first objective, and makes its records folder.</summary>
public sealed class ProjectFirstRow(IProjectRepository projects)
{
    /// <summary>
    /// Adds the row with <paramref name="repos"/> and <paramref name="branch"/>, or the project's branch for it when none is
    /// given, and returns the records folder.
    /// </summary>
    public string Add(string home, string project, string key, string repos, string? branch)
    {
        string text = File.ReadAllText(Path.Combine(home, ProjectFile.FileName));
        ProjectFile file = ProjectFileReader.Read(project, text).File
                   ?? throw new ProjectEditRefusedException("the new project.md does not read");
        ProjectObjective first = file.Objectives.FirstOrDefault()
                    ?? throw new ProjectEditRefusedException("the new project.md has no objective");
        string rowBranch = string.IsNullOrWhiteSpace(branch) ? AddToProjectFlow.BranchFor(file, project) : branch.Trim();
        ProjectWorkstreamRow row = new ProjectWorkstreamRow(key, project, rowBranch, repos, 0);
        ProjectFileReading reading = ProjectFileReading.Read(file) with { Folder = home, Text = text };

        projects.Apply(reading, current => ProjectFileEditor.AddRow(current, first.Number, row));

        string records = Path.Combine(home, WorkstreamArtefacts.WorkFolder, project);
        Directory.CreateDirectory(records);

        return records;
    }
}
