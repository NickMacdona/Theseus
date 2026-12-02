using Theseus.Model.Abstractions;

namespace Theseus.Tests.Duties;

/// <summary>A clock the duty tests move by hand.</summary>
public sealed class DutyTestClock(DateTimeOffset start) : IClock
{
    /// <inheritdoc />
    public DateTimeOffset UtcNow { get; set; } = start;
}
