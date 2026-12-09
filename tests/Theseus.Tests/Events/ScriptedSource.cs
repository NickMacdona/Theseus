using System.Diagnostics;
using Theseus.Core.Events;
using Theseus.Core.Pack;
using Theseus.Tests.Pack;

namespace Theseus.Tests.Events;

/// <summary>
/// The event sources of the <c>tests/packs/events</c> pack, run as real processes with no window:
/// <see cref="PackProcessRunner"/> starts every source with <c>CreateNoWindow</c>. The scripted
/// source plays whatever lines a test appends to its play file and records the watch lines it is sent.
/// </summary>
internal sealed class ScriptedSource : IDisposable
{
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly string _folder = Pr.TempFolder("source");

    public ScriptedSource()
    {
        Manifest = ((PackBinding.Loaded)PackLoader.Load(TestPacks.Folder("events"))).Manifest;
    }

    public PackManifest Manifest { get; }

    public string PlayFile => Path.Combine(_folder, "play.jsonl");

    public string RecordFile => Path.Combine(_folder, "record.jsonl");

    /// <summary>Short waits, so a restart takes milliseconds, and the two files the scripted source reads its orders from.</summary>
    public EventSourceOptions Options => new()
    {
        InitialBackoff = TimeSpan.FromMilliseconds(50),
        MaximumBackoff = TimeSpan.FromMilliseconds(400),
        StableAfter = TimeSpan.FromMinutes(5),
        FailedAfterQuickExits = 3,
        StopGrace = TimeSpan.FromSeconds(5),
        Environment = new Dictionary<string, string>
        {
            ["THESEUS_EVENTS_PLAY"] = PlayFile,
            ["THESEUS_EVENTS_RECORD"] = RecordFile,
        },
    };

    public PackEventSource Source(string name) => Manifest.EventSources.Single(source => source.Name == name);

    public void Play(params string[] lines) =>
        File.AppendAllText(PlayFile, string.Concat(lines.Select(line => line + "\n")));

    /// <summary>What the source has recorded: a <c>#started &lt;pid&gt;</c> line per start, then each line it was sent.</summary>
    public IReadOnlyList<string> Recorded()
    {
        if (!File.Exists(RecordFile))
        {
            return [];
        }

        using FileStream stream = new(RecordFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream);

        return [.. reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r'))];
    }

    public IReadOnlyList<string> WatchLines() => [.. Recorded().Where(line => !line.StartsWith('#'))];

    public IReadOnlyList<int> StartedProcesses() =>
        [.. Recorded().Where(line => line.StartsWith("#started ", StringComparison.Ordinal)).Select(line => int.Parse(line[9..]))];

    public static async Task<T> EventuallyAsync<T>(string what, Func<T?> probe)
        where T : class
    {
        Stopwatch waited = Stopwatch.StartNew();

        while (true)
        {
            if (probe() is { } found)
            {
                return found;
            }

            if (waited.Elapsed > Patience)
            {
                Assert.Fail($"Timed out after {Patience} waiting for {what}.");
            }

            await Task.Delay(25);
        }
    }

    public static Task UntilAsync(string what, Func<bool> condition) =>
        EventuallyAsync(what, () => condition() ? "yes" : null);

    public static bool HasExited(int processId)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);

            return process.WaitForExit(TimeSpan.FromSeconds(10));
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    public void Dispose()
    {
        foreach (int processId in StartedProcesses())
        {
            try
            {
                using Process process = Process.GetProcessById(processId);

                if (process.ProcessName.StartsWith("powershell", StringComparison.OrdinalIgnoreCase))
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5_000);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
            }
        }

        Directory.Delete(_folder, recursive: true);
    }
}
