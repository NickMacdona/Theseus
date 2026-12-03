using Theseus.Model.Diagnostics;
using Theseus.Model.Projects;

namespace Theseus.Infrastructure.Persistence.Projects;

/// <summary>
/// Watches the projects folder, subfolders included, and raises <see cref="Changed"/> once a burst of changes has gone
/// quiet, or at the latest <c>longest</c> after its first change, so a session writing several records costs one read and
/// a file written steadily cannot hold reads off. The change names the projects it was in, so only those are read again.
/// A lost-events error is reported as a change anywhere; any other error (the folder deleted under it) ends the watcher,
/// so the next <see cref="Watch"/> starts again.
/// </summary>
public sealed class ProjectFolderWatcher : IProjectFolderEvents, IDisposable
{
    private readonly TimeSpan _quiet;
    private readonly TimeSpan _longest;
    private readonly Func<DateTimeOffset> _now;
    private readonly Timer _timer;
    private readonly object _gate = new();

    private FileSystemWatcher? _watcher;
    private string? _folder;
    private string? _unwatchable;
    private DateTimeOffset? _firstChange;
    private HashSet<string>? _changedProjects = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates a watcher that watches nothing until <see cref="Watch"/>.</summary>
    /// <param name="quiet">How long after the last change it is called.</param>
    /// <param name="longest">How long after the first change of a burst it is called at the latest.</param>
    /// <param name="now">The clock.</param>
    public ProjectFolderWatcher(TimeSpan quiet, TimeSpan longest, Func<DateTimeOffset>? now = null)
    {
        _quiet = quiet;
        _longest = longest;
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _timer = new Timer(_ => Quiet(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <inheritdoc />
    public event EventHandler<ProjectFolderChange>? Changed;

    /// <inheritdoc />
    public ProjectFolderWatch Watch(string? folder)
    {
        string? key = ProjectsFolderPath.Normalize(folder) is { Length: > 0 } normal ? normal : null;

        lock (_gate)
        {
            if (_watcher is not null && string.Equals(key, _folder, StringComparison.OrdinalIgnoreCase))
            {
                // A folder moved away raises no event inside it, since the watcher follows its handle.
                if (Directory.Exists(key))
                {
                    return ProjectFolderWatch.Watching;
                }

                Stop();

                return ProjectFolderWatch.NotWatching;
            }

            Stop();
            _folder = key;

            if (key is null || !Directory.Exists(key))
            {
                return ProjectFolderWatch.NotWatching;
            }

            FileSystemWatcher? watcher = null;

            try
            {
                watcher = new FileSystemWatcher(key)
                {
                    IncludeSubdirectories = true,
                    InternalBufferSize = 64 * 1024,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                };

                watcher.Changed += (_, args) => Poke(key, args.FullPath);
                watcher.Created += (_, args) => Poke(key, args.FullPath);
                watcher.Deleted += (_, args) => Poke(key, args.FullPath);
                watcher.Renamed += (_, args) =>
                {
                    Poke(key, args.OldFullPath);
                    Poke(key, args.FullPath);
                };
                FileSystemWatcher started = watcher;
                watcher.Error += (_, args) => Failed(started, key, args.GetException());
                watcher.EnableRaisingEvents = true;
                _watcher = watcher;
                _unwatchable = null;

                return ProjectFolderWatch.Started;
            }
            catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
            {
                watcher?.Dispose();

                // Asked again on every board refresh, so said once per folder, not every time.
                if (!string.Equals(_unwatchable, key, StringComparison.OrdinalIgnoreCase))
                {
                    _unwatchable = key;
                    TheseusLog.Warning(exception, "Could not watch the projects folder {Folder}; it is read on every refresh instead", key);
                }

                return ProjectFolderWatch.NotWatching;
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            Stop();
        }

        _timer.Dispose();
    }

    private void Failed(FileSystemWatcher watcher, string folder, Exception exception)
    {
        if (exception is not InternalBufferOverflowException)
        {
            TheseusLog.Warning(exception, "Watching the projects folder {Folder} stopped; it is watched again on the next refresh", folder);

            lock (_gate)
            {
                if (ReferenceEquals(_watcher, watcher))
                {
                    Stop();
                }
            }
        }
        else
        {
            TheseusLog.Warning(exception, "Watching the projects folder {Folder} may have missed changes; reading it again", folder);
        }

        Poke(folder, null);
    }

    private void Quiet()
    {
        ProjectFolderChange change;

        lock (_gate)
        {
            _firstChange = null;
            change = _changedProjects is null ? ProjectFolderChange.Anywhere : new ProjectFolderChange(_changedProjects);
            _changedProjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        Changed?.Invoke(this, change);
    }

    // A path under a project's home names that project; anything else, or a lost event, means the whole folder.
    private void Poke(string folder, string? path)
    {
        lock (_gate)
        {
            string? project = path is null ? null : ProjectOf(folder, path);

            if (project is null)
            {
                _changedProjects = null;
            }
            else
            {
                _changedProjects?.Add(project);
            }

            DateTimeOffset now = _now();
            _firstChange ??= now;

            TimeSpan latest = _firstChange.Value + _longest - now;
            TimeSpan wait = latest < _quiet ? latest : _quiet;

            _timer.Change(wait < TimeSpan.Zero ? TimeSpan.Zero : wait, Timeout.InfiniteTimeSpan);
        }
    }

    private static string? ProjectOf(string folder, string path)
    {
        string relative = Path.GetRelativePath(folder, path);

        if (relative == "." || relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            return null;
        }

        int separator = relative.IndexOfAny(['\\', '/']);

        return separator < 0 ? relative : relative[..separator];
    }

    private void Stop()
    {
        _watcher?.Dispose();
        _watcher = null;
    }
}
