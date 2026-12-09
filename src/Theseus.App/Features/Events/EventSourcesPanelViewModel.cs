using Theseus.App.ViewModels;
using Theseus.Core.Events;

namespace Theseus.App.Features.Events;

/// <param name="State">The source's state in a word, upper case when it needs looking at.</param>
/// <param name="NeedsAttention">Degraded, restarting or failed.</param>
public sealed record EventSourceRow(string Name, string State, string Message, string Counts, bool NeedsAttention);

/// <summary>The side panel that shows, for as long as the window is open, whether each event source is running.</summary>
public sealed class EventSourcesPanelViewModel : ObservableObject
{
    private IReadOnlyList<EventSourceRow> _sources = [];

    public IReadOnlyList<EventSourceRow> Sources => _sources;

    /// <summary>Call on the UI thread.</summary>
    public void Show(IReadOnlyList<EventSourceStatus> statuses)
    {
        ArgumentNullException.ThrowIfNull(statuses);

        IReadOnlyList<EventSourceRow> rows = [.. statuses.Select(Row)];

        if (_sources.SequenceEqual(rows))
        {
            return;
        }

        _sources = rows;
        Raise(nameof(Sources));
    }

    public static EventSourceRow Row(EventSourceStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);

        List<string> counts = [];

        if (status.Restarts > 0)
        {
            counts.Add($"restarted {status.Restarts} time{(status.Restarts == 1 ? string.Empty : "s")}");
        }

        if (status.SkippedLines > 0)
        {
            counts.Add($"{status.SkippedLines} line{(status.SkippedLines == 1 ? string.Empty : "s")} skipped; the log has each one");
        }

        return new EventSourceRow(
            status.Source,
            Word(status.State),
            status.Message,
            string.Join(", ", counts),
            status.State is EventSourceState.Degraded or EventSourceState.Restarting or EventSourceState.Failed);
    }

    public static string Word(EventSourceState state) => state switch
    {
        EventSourceState.NotStarted => "not started",
        EventSourceState.Running => "running",
        EventSourceState.Degraded => "DEGRADED",
        EventSourceState.Restarting => "RESTARTING",
        EventSourceState.Failed => "FAILED",
        _ => "stopped",
    };
}
