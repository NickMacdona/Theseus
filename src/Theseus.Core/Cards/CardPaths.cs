namespace Theseus.Core.Cards;

/// <summary>
/// Where a card's files live under the cards root. Card keys and section names arrive from plan
/// file names and from sessions through tools, so both are checked before they reach the file system.
/// </summary>
public sealed class CardPaths
{
    private const string LogFileName = "log.jsonl";
    private const string SectionExtension = ".json";

    private static readonly HashSet<char> Forbidden = [.. Path.GetInvalidFileNameChars(), '/', '\\', ':'];

    private readonly string _root;

    /// <exception cref="ArgumentException">The root is not a full path.</exception>
    public CardPaths(string cardsRoot)
    {
        if (!Path.IsPathFullyQualified(cardsRoot))
        {
            throw new ArgumentException($"The cards root '{cardsRoot}' is not a full path.", nameof(cardsRoot));
        }

        _root = Path.GetFullPath(cardsRoot);
    }

    public string Root => _root;

    public string FolderFor(string cardKey) => Path.Combine(_root, Checked(cardKey, "card key"));

    public string SectionFile(string cardKey, string section) =>
        Path.Combine(FolderFor(cardKey), Checked(section, "section name") + SectionExtension);

    public string LogFile(string cardKey) => Path.Combine(FolderFor(cardKey), LogFileName);

    public static string SectionFileName(string section) => Checked(section, "section name") + SectionExtension;

    /// <exception cref="ArgumentException">The name could address anything but one file or folder of its own.</exception>
    internal static string Checked(string name, string what)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"A {what} cannot be empty.");
        }

        // Windows drops trailing dots and spaces, so "key." and "key" would be one folder.
        if (name.Any(Forbidden.Contains) || name is "." or ".." || name.EndsWith('.') || name.EndsWith(' ')
            || name.StartsWith(' '))
        {
            throw new ArgumentException($"'{name}' is not a usable {what}: it must be a plain name, not a path.");
        }

        return name;
    }
}
