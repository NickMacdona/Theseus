using Theseus.Core.Features;

namespace Theseus.Core.Liveness;

/// <summary>The liveness feature's settings, in <c>features/liveness.json</c>. Durations are written as <c>"hh:mm:ss"</c>.</summary>
public sealed record LivenessSettings
{
    public const string Feature = "liveness";

    /// <summary>Awake time without a transcript line, with no tool call open, after which a working session or sub-agent is quiet.</summary>
    public TimeSpan QuietBetweenToolCalls { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>The same while a tool call is open: a long build or test run is normal.</summary>
    public TimeSpan QuietDuringToolCall { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Awake time without a line after which a working session, or an unfinished sub-agent, is
    /// shown as probably dead; such a sub-agent is no longer counted as running.
    /// </summary>
    public TimeSpan GoneAfter { get; init; } = TimeSpan.FromHours(1);

    /// <summary>How long a finished or dead sub-agent stays listed.</summary>
    public TimeSpan SubAgentRetention { get; init; } = TimeSpan.FromHours(1);

    /// <summary>How often the clock-gap detector looks at the clock.</summary>
    public TimeSpan GapTickInterval { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// How much later than <see cref="GapTickInterval"/> a tick may come before the gap counts as
    /// sleep. Above timer lateness under load, below every quiet threshold.
    /// </summary>
    public TimeSpan GapTolerance { get; init; } = TimeSpan.FromSeconds(60);

    /// <exception cref="FeatureSettingsException">A value is zero, negative, or contradicts another; the message names the property.</exception>
    public LivenessSettings Validated(string path)
    {
        Positive(path, nameof(QuietBetweenToolCalls), QuietBetweenToolCalls);
        Positive(path, nameof(QuietDuringToolCall), QuietDuringToolCall);
        Positive(path, nameof(GoneAfter), GoneAfter);
        Positive(path, nameof(SubAgentRetention), SubAgentRetention);
        Positive(path, nameof(GapTickInterval), GapTickInterval);
        Positive(path, nameof(GapTolerance), GapTolerance);

        TimeSpan longestQuiet = QuietDuringToolCall > QuietBetweenToolCalls ? QuietDuringToolCall : QuietBetweenToolCalls;

        if (GoneAfter <= longestQuiet)
        {
            throw new FeatureSettingsException(path,
                $"The setting {nameof(GoneAfter)} in {path} is {GoneAfter}, which must be longer than both quiet thresholds ({nameof(QuietBetweenToolCalls)} {QuietBetweenToolCalls}, {nameof(QuietDuringToolCall)} {QuietDuringToolCall}).");
        }

        return this;
    }

    private static void Positive(string path, string name, TimeSpan value)
    {
        if (value <= TimeSpan.Zero)
        {
            throw new FeatureSettingsException(path, $"The setting {name} in {path} is {value}; it must be longer than zero.");
        }
    }
}
