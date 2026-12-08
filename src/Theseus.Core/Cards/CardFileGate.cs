using System.Collections.Concurrent;

namespace Theseus.Core.Cards;

/// <summary>
/// One writer at a time per file, across every store instance in this process. The atomic write
/// goes through a fixed temporary name beside the file, so two writers of one file would collide on it.
/// </summary>
internal static class CardFileGate
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);

    public static async Task<IDisposable> EnterAsync(string path, CancellationToken cancellationToken)
    {
        SemaphoreSlim gate = Gates.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        return new Releaser(gate);
    }

    private sealed class Releaser(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }
}
