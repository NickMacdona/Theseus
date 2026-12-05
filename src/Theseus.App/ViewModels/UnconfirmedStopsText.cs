namespace Theseus.App.ViewModels;

/// <summary>What the strip says of sessions asked to stop just before Theseus closed, which are still running.</summary>
/// <param name="titles">Their cards' titles.</param>
public sealed class UnconfirmedStopsText(IReadOnlyList<string> titles)
{
    /// <summary>The sentence, naming each; empty when there are none.</summary>
    public string Text => titles.Count switch
    {
        0 => string.Empty,
        1 => $"{titles[0]} was asked to stop just before Theseus closed, and is still running. Close it, or leave it running.",
        _ => $"{string.Join(", ", titles.Take(titles.Count - 1))} and {titles[^1]} were asked to stop just before Theseus closed, "
             + "and are still running. Close them, or leave them running.",
    };
}
