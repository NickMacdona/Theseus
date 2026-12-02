namespace Theseus.Tests.Diagnostics;

/// <summary>A clock that moves only when a test moves it, so a duration is exact rather than whatever the machine took.</summary>
internal sealed class SteppedTimeProvider : TimeProvider
{
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _ticks;

    public void Advance(TimeSpan by) => _ticks += by.Ticks;

    public void Advance(double milliseconds) => Advance(TimeSpan.FromMilliseconds(milliseconds));
}
