namespace Theseus.Model.Domain;

/// <summary>
/// One axis of the board's grid: its stages, the columns, or its areas, the rows. The owner names and orders both, so a
/// card carries its place by name and the name is matched loosely: "InFlight" renamed "In flight" is the same column,
/// and its cards are not swept elsewhere over a space.
///
/// The area is also what a session's terminal window is named after, which is why it is separate from the stage: a
/// window named after a stage would be renamed every time work advanced, and a session cannot move between windows.
/// </summary>
public sealed class BoardAxis
{
    /// <summary>
    /// What the first row is called when a board has areas but a card has none. Not "other": a row named for nothing
    /// becomes a permanent home for everything nobody classified, and this is meant to be renamed or emptied.
    /// </summary>
    public const string Unfiled = "Unfiled";

    private BoardAxis(IReadOnlyList<string> defaults) => Default = defaults;

    /// <summary>The board's stages, its columns.</summary>
    public static BoardAxis Stages { get; } = new(["Today", "In flight", "Parked", "Done"]);

    /// <summary>The board's areas, its rows.</summary>
    public static BoardAxis Areas { get; } = new([Unfiled]);

    /// <summary>The names a board starts with on this axis.</summary>
    public IReadOnlyList<string> Default { get; }

    /// <summary>
    /// The name a card is placed under. A card whose name was renamed beyond recognition, or deleted, lands on the first
    /// one rather than vanishing from a board it is still part of.
    /// </summary>
    public string Resolve(string? stored, IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);

        if (names.Count == 0)
        {
            return Default[0];
        }

        return names.FirstOrDefault(name => Same(name, stored)) ?? names[0];
    }

    /// <summary>
    /// The names as they will be used: blanks and duplicates dropped, and the defaults when nothing usable is left, since
    /// a board with no columns or rows has nowhere to put a card.
    /// </summary>
    public IReadOnlyList<string> Sanitise(IEnumerable<string>? names)
    {
        if (names is null)
        {
            return Default;
        }

        List<string> kept = new List<string>();

        foreach (string name in names.Select(name => name?.Trim()).OfType<string>())
        {
            if (name.Length > 0 && !kept.Any(existing => Same(existing, name)))
            {
                kept.Add(name);
            }
        }

        return kept.Count > 0 ? kept : Default;
    }

    /// <summary>Whether two names mean the same column or row, ignoring case and punctuation.</summary>
    public bool Same(string name, string? other) => LooseName.Same(name, other);
}
