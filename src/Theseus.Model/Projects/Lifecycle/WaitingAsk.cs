using System.Text.RegularExpressions;

namespace Theseus.Model.Projects;

/// <summary>
/// One ask of a criterion's waiting note: a note may list several, each on its own whom.
/// </summary>
/// <param name="IsOwner">Whether it is written as the owner's (<c>owner:</c>).</param>
/// <param name="What">What it waits for, in plain words.</param>
public sealed record WaitingAsk(bool IsOwner, string What)
{
    /// <summary>The longest a whom may be, as the file's grammar reads it.</summary>
    public const int LongestWho = 80;

    /// <summary>
    /// The fewest answers a question to a person offers: he chooses from listed actions, and answering in his own words is a
    /// last resort.
    /// </summary>
    public const int FewestOptions = 2;

    /// <summary>The most answers a question to a person offers, as the question tool allows.</summary>
    public const int MostOptions = 4;

    // An older line's "Who: what" is read as a whom only when Who is short, as a name or team is: "Decide: A or B" or "confirm
    // the URL: https://..." stay the owner's asks (review of the follow-on, finding 5).
    private const int MostWordsInAWho = 4;

    /// <summary>Whom it names, for an ask written <c>on &lt;who&gt;: …</c>; null otherwise.</summary>
    public string? On { get; init; }

    /// <summary>Whether it waits on work.</summary>
    public bool IsWork => !IsOwner && On is null;

    /// <summary>
    /// Who it is on, when not the owner and not work: its <c>on &lt;who&gt;:</c>, or, for an <c>owner:</c> line written
    /// before that form, the "Who" of "Who: what" unless it names the owner. Null when it is the owner's, or work's.
    /// </summary>
    /// <param name="ownerNames">The owner's names, matched as whole words for lines written before the <c>on</c> form.</param>
    public string? Who(IReadOnlyCollection<string> ownerNames)
    {
        ArgumentNullException.ThrowIfNull(ownerNames);

        if (On is not null)
        {
            return NamesTheOwner(On, ownerNames) ? null : On;
        }

        // An ask written since 1.6b carries its options, so it is a question of the owner's, whatever colon it holds
        // ("Merge strategy: squash or rebase? [Squash | Rebase]", review of 1.6b, finding 1).
        if (!IsOwner || Options.Count > 0)
        {
            return null;
        }

        int colon = What.IndexOf(": ", StringComparison.Ordinal);

        if (colon <= 0 || colon > LongestWho)
        {
            return null;
        }

        string who = What[..colon].Trim();

        // A wait naming the owner and others, "the product team with <owner>", is his.
        return who.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > MostWordsInAWho || NamesTheOwner(who, ownerNames) ? null : who;
    }

    private static readonly Regex Parts = new(@"^(?<question>.*?)\s*(?:\[(?<options>[^\[\]]*)\])?\s*(?:\(from phase (?<phase>\d+)\))?$",
        RegexOptions.CultureInvariant | RegexOptions.Singleline);

    /// <summary>
    /// What it asks, without its options or phase: a question a colleague understands with no context, for an ask written
    /// since 1.6b, or an older ask's own words.
    /// </summary>
    public string Question => Parts.Match(What).Groups["question"].Value.Trim();

    /// <summary>The answers it offers, from the <c>[A | B]</c> after its question; empty for an older ask.</summary>
    public IReadOnlyList<string> Options => Parts.Match(What).Groups["options"] is { Success: true } options
        ? [.. options.Value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]
        : [];

    /// <summary>The phase it is asked for, from a trailing <c>(from phase N)</c>; null when it is asked now.</summary>
    public int? FromPhase => Parts.Match(What).Groups["phase"] is { Success: true } phase ? int.Parse(phase.Value, System.Globalization.CultureInfo.InvariantCulture) : null;

    /// <summary>The same ask, asked for a phase: "Not now: ask me when phase N starts" (1.6b).</summary>
    public WaitingAsk Later(int phase) => this with { What = Words(Question, Options, phase) };

    /// <summary>An ask's words as the file holds them: the question, its options in brackets, and the phase it waits for.</summary>
    public static string Words(string question, IReadOnlyList<string> options, int? phase)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(options);

        return question.Trim()
               + (options.Count == 0 ? string.Empty : $" [{string.Join(" | ", options.Select(option => option.Trim()))}]")
               + (phase is { } number ? $" (from phase {number})" : string.Empty);
    }

    /// <summary>Whether a whom may be written in the file: one to <see cref="LongestWho"/> characters, no colon or semicolon.</summary>
    public static bool IsWritableWho(string? who) =>
        who?.Trim() is { Length: > 0 and <= LongestWho } trimmed && trimmed.IndexOfAny([':', ';']) < 0;

    private static bool NamesTheOwner(string who, IReadOnlyCollection<string> ownerNames) =>
        Regex.IsMatch(who, "^(owner|you|me)$", RegexOptions.IgnoreCase)
        || ownerNames.Any(name => name.Length > 0 && Regex.IsMatch(who, $@"\b{Regex.Escape(name)}\b", RegexOptions.IgnoreCase));

    /// <summary>Whether it waits on the owner.</summary>
    public bool IsOnOwner(IReadOnlyCollection<string> ownerNames) => IsOwner && Who(ownerNames) is null;

    /// <summary>What it asks, without the "Who: " of an older line naming someone else.</summary>
    public string Asked(IReadOnlyCollection<string> ownerNames) =>
        On is null && Who(ownerNames) is { } who ? What[(who.Length + 2)..].Trim() : What;
}
