using System.Globalization;
using System.Text.RegularExpressions;

namespace Theseus.Model.Projects;

/// <summary>
/// The prose a session writes for a project's overview, kept in <c>overview\notes.md</c>: how the project fits in, the
/// design decisions in short, the date it was written and a snapshot of the records it rests on.
/// </summary>
public sealed partial class OverviewNotes
{
    /// <summary>The notes' file name, in the overview folder.</summary>
    public const string FileName = "notes.md";

    /// <summary>The heading of the prose on how the project fits in.</summary>
    public const string FitsIn = "How it fits in";

    /// <summary>The heading of the decisions in short.</summary>
    public const string InShort = "Design decisions in short";

    /// <summary>The heading of the snapshot.</summary>
    public const string SnapshotHeading = "Snapshot";

    private readonly ProjectFileSections _sections;

    /// <summary>Reads the notes' text.</summary>
    public OverviewNotes(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        _sections = new ProjectFileSections(text);
        Written = WrittenLine().Match(text) is { Success: true } found
                  && DateOnly.TryParseExact(found.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date)
            ? date
            : null;
        Snapshot = JsonBlock().Match(_sections.Section(SnapshotHeading)) is { Success: true } json ? SnapshotIn(json.Groups[1].Value) : null;
    }

    /// <summary>When it was written, from its <c>Written:</c> line; null when it has none.</summary>
    public DateOnly? Written { get; }

    /// <summary>The records it rests on, as they stood; null when it has none that reads.</summary>
    public OverviewSnapshot? Snapshot { get; }

    /// <summary>The prose on how the project fits in; empty when there is none.</summary>
    public string HowItFitsIn => _sections.Section(FitsIn);

    /// <summary>The design decisions in short; empty when there are none.</summary>
    public string DecisionsInShort => _sections.Section(InShort);

    /// <summary>The line said above the prose: when it was written and what has moved since.</summary>
    public string Band(OverviewSnapshot now)
    {
        ArgumentNullException.ThrowIfNull(now);

        string written = Written is { } date ? $"Written {date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}" : "No date written";

        if (Snapshot is null)
        {
            return $"{written}, with no snapshot of the records it rests on, so whether they have moved is not known.";
        }

        string moved = Snapshot.MovedSince(now);

        return moved.Length == 0
            ? $"{written}; the records it rests on have not moved since."
            : $"{written}; since then {moved}. Ask a session to refresh it.";
    }

    private static OverviewSnapshot? SnapshotIn(string json)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<OverviewSnapshot>(json, OverviewSnapshot.Options);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^Written: (\d{4}-\d{2}-\d{2})\s*$", RegexOptions.Multiline)]
    private static partial Regex WrittenLine();

    [GeneratedRegex(@"```json\s*\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex JsonBlock();
}
