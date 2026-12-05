namespace Theseus.Model.Diagnostics;

/// <summary>
/// What the splash screen says while Theseus starts: one plain line for what it is doing, and, once start-up has taken
/// longer than <see cref="Patience"/>, a second saying how long it has waited on that. Written by the start-up's thread
/// and read by the splash screen's.
/// </summary>
public sealed class StartupProgress
{
    /// <summary>How long start-up runs before the splash screen says what it is waiting on.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly TimeProvider _clock;
    private readonly DateTimeOffset _started;
    private volatile Step _step;

    /// <summary>Starts timing a start-up.</summary>
    public StartupProgress(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        _clock = clock;
        _started = clock.GetUtcNow();
        _step = new Step("Starting…", _started);
    }

    /// <summary>What start-up is doing now, as the owner reads it.</summary>
    public string Line => _step.Doing;

    /// <summary>How long start-up has waited on its current step, once it has run long; empty until then.</summary>
    public string Waiting
    {
        get
        {
            DateTimeOffset now = _clock.GetUtcNow();
            Step step = _step;

            return now - _started < Patience
                ? string.Empty
                : $"Taking longer than usual: waiting on this for {Seconds(now - step.Since)}, {Seconds(now - _started)} since Theseus started.";
        }
    }

    /// <summary>Says what start-up does next.</summary>
    public void Doing(string what) => _step = new Step(what, _clock.GetUtcNow());

    private static string Seconds(TimeSpan span) => $"{Math.Max(0, (int)span.TotalSeconds)} s";

    private sealed record Step(string Doing, DateTimeOffset Since);
}
