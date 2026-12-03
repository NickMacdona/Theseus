namespace Theseus.Model.Projects;

/// <summary>Says when files under the projects folder change, and in which projects.</summary>
public interface IProjectFolderEvents
{
    /// <summary>Raised on a worker thread once a burst of changes has gone quiet.</summary>
    event EventHandler<ProjectFolderChange>? Changed;

    /// <summary>
    /// Watches a folder, replacing any watched before; null or empty watches nothing. Says whether it started watching
    /// just now, is still watching, or cannot watch.
    /// </summary>
    ProjectFolderWatch Watch(string? folder);
}
