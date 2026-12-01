using System.Collections.Concurrent;
using System.Diagnostics;

namespace Theseus.Tests.Windows;

/// <summary>
/// Collects the binding errors WPF traces, which it otherwise writes only to a debugger's output: a misspelt path in
/// markup draws an empty field and passes every test that does not look at that field.
/// </summary>
public sealed class BindingErrorListener : TraceListener
{
    private readonly ConcurrentQueue<string> _errors = new();

    /// <summary>Hands over the errors traced since the last call, and forgets them.</summary>
    public IReadOnlyList<string> Take()
    {
        List<string> taken = [];

        while (_errors.TryDequeue(out string? error))
        {
            taken.Add(error);
        }

        return taken;
    }

    /// <inheritdoc />
    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message)
    {
        if (eventType is TraceEventType.Error or TraceEventType.Critical)
        {
            _errors.Enqueue(message ?? string.Empty);
        }
    }

    /// <inheritdoc />
    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? format,
        params object?[]? args) =>
        TraceEvent(eventCache, source, eventType, id, args is { Length: > 0 } && format is not null
            ? string.Format(System.Globalization.CultureInfo.InvariantCulture, format, args)
            : format);

    /// <inheritdoc />
    public override void Write(string? message)
    {
    }

    /// <inheritdoc />
    public override void WriteLine(string? message)
    {
    }
}
