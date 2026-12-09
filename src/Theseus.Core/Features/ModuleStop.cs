using Theseus.Core.Diagnostics;

namespace Theseus.Core.Features;

/// <summary>
/// Something a module started that must be stopped before the process ends: a child process, a
/// background worker, a timer. <c>registry.Add(ModuleStop.Of("event sources", host))</c>. The
/// application stops them in reverse registration order once the refresh pipeline has stopped, so
/// no refresh reaches a stopped module; never hook the application's exit event instead.
/// </summary>
/// <param name="Name">Names what did not stop in time, in the log.</param>
public sealed record ModuleStop(string Name, Func<ValueTask> StopAsync)
{
    public static ModuleStop Of(string name, IAsyncDisposable target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(target);

        return new ModuleStop(name, target.DisposeAsync);
    }

    public static ModuleStop Of(string name, IDisposable target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(target);

        return new ModuleStop(name, () =>
        {
            target.Dispose();

            return ValueTask.CompletedTask;
        });
    }
}

public static class ModuleStops
{
    /// <summary>How long one module is given to stop.</summary>
    public static readonly TimeSpan DefaultLimit = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Stops everything registered, last registered first, each within <paramref name="limitEach"/>.
    /// One that fails or overruns is logged by name and the rest are still stopped.
    /// </summary>
    /// <returns>The names of those that did not stop.</returns>
    public static async Task<IReadOnlyList<string>> StopAllAsync(IReadOnlyList<ModuleStop> stops, TimeSpan limitEach)
    {
        ArgumentNullException.ThrowIfNull(stops);

        List<string> notStopped = [];

        foreach (ModuleStop stop in stops.Reverse())
        {
            try
            {
                await Task.Run(async () => await stop.StopAsync().ConfigureAwait(false)).WaitAsync(limitEach).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                TheseusLog.Warning("{Module} had not stopped {Limit} after it was asked to", stop.Name, limitEach);
                notStopped.Add(stop.Name);
            }
            catch (Exception exception)
            {
                // Shutdown: the others still have to be stopped, and nothing is left to retry this one.
                TheseusLog.Error(exception, "{Module} failed while stopping", stop.Name);
                notStopped.Add(stop.Name);
            }
        }

        return notStopped;
    }
}
