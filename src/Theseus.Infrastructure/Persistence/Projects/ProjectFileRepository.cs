using Theseus.Model.Diagnostics;
using Theseus.Model.Persistence;
using Theseus.Model.Projects;

namespace Theseus.Infrastructure.Persistence.Projects;

/// <summary>
/// The projects folder as plain files: every subfolder that holds a project file is a project, named by the folder,
/// with its slugs' records read from its work folder.
/// </summary>
public sealed class ProjectFileRepository : IProjectRepository
{
    private static readonly byte[] ByteOrderMark = [0xEF, 0xBB, 0xBF];

    private readonly WorkstreamRecordsFolder _records = new();

    /// <inheritdoc />
    public IReadOnlyList<ProjectFileReading> ReadAll(string? projectsFolder)
    {
        string folder = ProjectsFolderPath.Normalize(projectsFolder);

        if (folder.Length == 0)
        {
            return [];
        }

        try
        {
            if (!Directory.Exists(folder))
            {
                return [Unreadable(folder, "the projects folder does not exist")];
            }

            return [.. Directory.EnumerateDirectories(folder)
                .Where(home => File.Exists(Path.Combine(home, ProjectFile.FileName)))
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(ReadProjectSafely)];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [Unreadable(folder, $"the projects folder could not be read: {exception.Message}")];
        }
    }

    /// <inheritdoc />
    public ProjectFileReading? Read(string projectsFolder, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        string home = Path.Combine(ProjectsFolderPath.Normalize(projectsFolder), name);

        return File.Exists(Path.Combine(home, ProjectFile.FileName)) ? ReadProjectSafely(home) : null;
    }

    /// <inheritdoc />
    public bool IsCurrent(ProjectFileReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        try
        {
            return reading is { Folder: { } home, Text: { } read }
                   && string.Equals(File.ReadAllText(Path.Combine(home, ProjectFile.FileName)), read, StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public string Apply(ProjectFileReading reading, Func<string, string> edit)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(edit);

        if (reading.Folder is not { } home || reading.Text is not { } read)
        {
            throw new ProjectEditRefusedException($"{reading.Name} was not read from a project folder");
        }

        string path = Path.Combine(home, ProjectFile.FileName);
        string now = TextIn(File.ReadAllBytes(path));

        if (!string.Equals(now, read, StringComparison.Ordinal))
        {
            throw Changed(path);
        }

        string edited = edit(now);
        byte[] before = File.ReadAllBytes(path);

        if (!string.Equals(TextIn(before), now, StringComparison.Ordinal))
        {
            throw Changed(path);
        }

        // A file that had a byte order mark keeps it: the atomic write adds none.
        AtomicFile.WriteAllText(path, HasMark(before) ? "﻿" + edited : edited);

        return edited;
    }

    private static ProjectEditRefusedException Changed(string path) =>
        new($"{path} changed since Theseus read it; try again once the board has caught up");

    private static bool HasMark(byte[] bytes) => bytes.AsSpan().StartsWith(ByteOrderMark);

    private static string TextIn(byte[] bytes) =>
        HasMark(bytes) ? System.Text.Encoding.UTF8.GetString(bytes, ByteOrderMark.Length, bytes.Length - ByteOrderMark.Length)
            : System.Text.Encoding.UTF8.GetString(bytes);

    // Reading runs whenever the folder changes; nothing it meets in one project may take the board down with it.
    private ProjectFileReading ReadProjectSafely(string home)
    {
        try
        {
            return ReadProject(home);
        }
        catch (Exception exception)
        {
            TheseusLog.Error(exception, "Reading the project in {Folder} failed", home);

            return Unreadable(home, $"could not be read: {exception.Message}");
        }
    }

    private ProjectFileReading ReadProject(string home)
    {
        string name = FolderName(home);
        string text = File.ReadAllText(Path.Combine(home, ProjectFile.FileName));
        ProjectFileReading reading = ProjectFileReader.Read(name, text) with { Folder = home, Text = text };

        if (reading.File is not { } file)
        {
            return reading;
        }

        Dictionary<string, WorkstreamArtefacts> artefacts = new Dictionary<string, WorkstreamArtefacts>(StringComparer.OrdinalIgnoreCase);

        foreach (ProjectWorkstreamRow row in file.Workstreams)
        {
            try
            {
                artefacts[row.Slug] = _records.Read(home, file, row.Slug);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // One slug's failure leaves that slug unread, never the project or the board.
                TheseusLog.Error(exception, "Reading the records of {Slug} in {Project} failed", row.Slug, name);
                artefacts[row.Slug] = WorkstreamArtefacts.NotStarted(row.Slug);
            }
        }

        return reading with { Artefacts = artefacts };
    }

    private static ProjectFileReading Unreadable(string folder, string reason) =>
        ProjectFileReading.Unreadable(FolderName(folder), reason) with { Folder = folder };

    private static string FolderName(string folder) => Path.GetFileName(folder.TrimEnd('\\', '/'));
}
