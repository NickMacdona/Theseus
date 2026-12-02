using System.Collections.Concurrent;

namespace Theseus.ViewModels.Tests.Primitives;

/// <summary>A window's thread in a test: work posted to it waits until the test runs it.</summary>
public sealed class RecordingContext : SynchronizationContext
{
    private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _posted = new();

    /// <summary>What has been posted and not yet run.</summary>
    public IReadOnlyCollection<(SendOrPostCallback Callback, object? State)> Posted => _posted;

    /// <inheritdoc />
    public override void Post(SendOrPostCallback d, object? state) => _posted.Enqueue((d, state));

    /// <summary>Runs everything posted, on the calling thread, as the context's own.</summary>
    public void RunPosted()
    {
        SynchronizationContext? before = Current;
        SetSynchronizationContext(this);

        try
        {
            while (_posted.TryDequeue(out (SendOrPostCallback Callback, object? State) item))
            {
                item.Callback(item.State);
            }
        }
        finally
        {
            SetSynchronizationContext(before);
        }
    }
}
