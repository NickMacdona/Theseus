using System.Text.Json;
using Theseus.Core.Persistence;

namespace Theseus.Core.Waits;

/// <summary>
/// The pauses the owner chose to leave, by card: the time of the pause he answered "Leave it paused" to. Its question is
/// not asked again until the card is paused again (1.6b: every answer clears its wait, and it does not come back).
/// </summary>
public sealed class LeftPaused
{
    private readonly string _path;
    private Dictionary<string, DateTimeOffset>? _left;

    /// <summary>Creates the record over its file, read when first asked.</summary>
    public LeftPaused(string path) => _path = path;

    /// <summary>Whether the owner left this card's pause, the one that began at this time or a later one.</summary>
    public bool IsLeft(string cardKey, DateTimeOffset pausedUtc) => Left().TryGetValue(cardKey, out var at) && at >= pausedUtc;

    /// <summary>Records that the owner left the card's pause that began at this time.</summary>
    public void Leave(string cardKey, DateTimeOffset pausedUtc)
    {
        var left = Left();
        left[cardKey] = pausedUtc;
        AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(left));
    }

    private Dictionary<string, DateTimeOffset> Left()
    {
        if (_left is not null)
        {
            return _left;
        }

        Dictionary<string, DateTimeOffset> read;

        try
        {
            read = AtomicFile.TryReadAllText(_path) is { } text ? JsonSerializer.Deserialize<Dictionary<string, DateTimeOffset>>(text) ?? [] : [];
        }
        catch (JsonException)
        {
            read = [];
        }

        return _left = new Dictionary<string, DateTimeOffset>(read, StringComparer.OrdinalIgnoreCase);
    }
}
