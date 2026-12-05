namespace Theseus.Model.Abstractions;

/// <inheritdoc />
public sealed class SystemClock : IClock
{
    /// <inheritdoc />
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
