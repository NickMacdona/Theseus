using Theseus.Model.Method;

namespace Theseus.Infrastructure.Persistence.Method;

/// <summary>
/// Watches a method folder's <c>method/</c> and <c>plugin/</c>, and raises <see cref="Changed"/> once changes have been
/// quiet for a moment, so an editor's save that writes several times costs one read.
/// </summary>
public sealed class MethodFolderWatcher : IMethodFolderEvents, IDisposable
{
    private static readonly string[] Watched = ["method", "plugin"];

    private readonly TimeSpan _quiet;
    private readonly Timer _timer;
    private readonly object _gate = new();
    private readonly List<FileSystemWatcher> _watchers = [];
    private string? _folder;

    /// <summary>Creates a watcher that watches nothing until <see cref="Watch"/>.</summary>
    /// <param name="quiet">How long after the last change it is raised.</param>
    public MethodFolderWatcher(TimeSpan quiet)
    {
        _quiet = quiet;
        _timer = new Timer(_ => Changed?.Invoke(this, EventArgs.Empty), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public void Watch(string? folder)
    {
        lock (_gate)
        {
            if (string.Equals(folder, _folder, StringComparison.OrdinalIgnoreCase) && _watchers.Count > 0)
            {
                return;
            }

            Stop();
            _folder = folder;

            if (folder is null)
            {
                return;
            }

            foreach (string part in Watched.Select(name => Path.Combine(folder, name)).Where(Directory.Exists))
            {
                try
                {
                    FileSystemWatcher watcher = new FileSystemWatcher(part)
                    {
                        IncludeSubdirectories = true,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                    };
                    watcher.Changed += (_, _) => Poke();
                    watcher.Created += (_, _) => Poke();
                    watcher.Deleted += (_, _) => Poke();
                    watcher.Renamed += (_, _) => Poke();
                    watcher.Error += (_, _) => Poke();
                    watcher.EnableRaisingEvents = true;
                    _watchers.Add(watcher);
                }
                catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
                {
                    // A part that cannot be watched is still read whenever the Method window opens or is refreshed.
                }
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

    private void Poke() => _timer.Change(_quiet, Timeout.InfiniteTimeSpan);

    private void Stop()
    {
        foreach (FileSystemWatcher watcher in _watchers)
        {
            watcher.Dispose();
        }

        _watchers.Clear();
    }
}
