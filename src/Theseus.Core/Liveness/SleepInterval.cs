namespace Theseus.Core.Liveness;

/// <summary>A span during which the machine was not running, and which detector reported it.</summary>
public sealed record SleepInterval(DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Source)
{
    public const string PowerSource = "power";

    public const string ClockGapSource = "clock-gap";

    public TimeSpan Duration => EndUtc - StartUtc;

    public bool Overlaps(DateTimeOffset fromUtc, DateTimeOffset toUtc) => StartUtc < toUtc && fromUtc < EndUtc;
}
