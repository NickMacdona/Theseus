using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Theseus.Core.Review;

/// <summary>
/// How a review comment is recognised as words a card's session itself sent. Sessions reply to
/// threads with the owner's credentials, so their replies come back marked as the owner's.
/// <para>
/// A text is normalised (trimmed, every run of whitespace made one space, lower-cased). Under
/// <see cref="MinLength"/> characters it has no fingerprint and is never suppressed. Otherwise its
/// fingerprint is its first <see cref="PrefixLength"/> characters, or all of it when shorter, and a
/// comment is the session's own when its fingerprint equals one taken from that session's tool input.
/// </para>
/// </summary>
public static partial class EchoFingerprints
{
    /// <summary>Long enough that "ok", "done", "fixed" or "will do, thanks" are never taken for an echo.</summary>
    public const int MinLength = 20;

    /// <summary>Long enough to tell two sentences apart; short enough that what a host appends or reflows further on does not matter.</summary>
    public const int PrefixLength = 64;

    /// <summary>Longer strings are only read up to here.</summary>
    public const int MaxScannedLength = 64 * 1024;

    private const int MaxDepth = 4;

    public static string Normalise(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        StringBuilder normal = new(text.Length);
        bool space = false;

        foreach (char character in text.AsSpan().Trim())
        {
            if (char.IsWhiteSpace(character))
            {
                space = true;

                continue;
            }

            if (space)
            {
                normal.Append(' ');
                space = false;
            }

            normal.Append(char.ToLowerInvariant(character));
        }

        return normal.ToString();
    }

    /// <summary>The fingerprint of a text, or null when it is too short to have one.</summary>
    public static string? Of(string text)
    {
        string normal = Normalise(text);

        if (normal.Length < MinLength)
        {
            return null;
        }

        string kept = normal.Length > PrefixLength ? normal[..PrefixLength] : normal;

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(kept)))[..32];
    }

    /// <summary>
    /// The fingerprints of what one tool call was given: every string value, and every string found
    /// in a value that is itself JSON. A value under a property named <c>command</c> is read as a
    /// shell command too: each whole line, each quoted argument and each here-document body.
    /// </summary>
    public static IReadOnlySet<string> FromToolInput(JsonElement input)
    {
        HashSet<string> found = new(StringComparer.Ordinal);

        Visit(input, null, found, 0);

        return found;
    }

    private static void Visit(JsonElement element, string? property, HashSet<string> found, int depth)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                Consider(element.GetString() ?? string.Empty, string.Equals(property, "command", StringComparison.OrdinalIgnoreCase), found, depth);
                break;
            case JsonValueKind.Object:
                foreach (JsonProperty child in element.EnumerateObject())
                {
                    Visit(child.Value, child.Name, found, depth);
                }

                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray())
                {
                    Visit(item, property, found, depth);
                }

                break;
        }
    }

    private static void Consider(string text, bool isCommand, HashSet<string> found, int depth)
    {
        if (text.Length > MaxScannedLength)
        {
            text = text[..MaxScannedLength];
        }

        Add(text, found);
        Nested(text, found, depth);

        if (!isCommand)
        {
            return;
        }

        foreach (string line in text.Split('\n'))
        {
            Add(line, found);
        }

        foreach (Match quoted in DoubleQuoted().Matches(text))
        {
            string inner = Unescape().Replace(quoted.Groups[1].Value, "$1");

            Add(inner, found);
            Nested(inner, found, depth);
        }

        foreach (Match quoted in SingleQuoted().Matches(text))
        {
            Add(quoted.Groups[1].Value, found);
            Nested(quoted.Groups[1].Value, found, depth);
        }

        foreach (Match body in HereDocument().Matches(text))
        {
            Add(body.Groups["body"].Value, found);
            Nested(body.Groups["body"].Value, found, depth);
        }

        foreach (Match body in HereString().Matches(text))
        {
            Add(body.Groups["body"].Value, found);
            Nested(body.Groups["body"].Value, found, depth);
        }
    }

    private static void Add(string text, HashSet<string> found)
    {
        if (Of(text) is { } fingerprint)
        {
            found.Add(fingerprint);
        }
    }

    private static void Nested(string text, HashSet<string> found, int depth)
    {
        ReadOnlySpan<char> trimmed = text.AsSpan().Trim();

        if (depth >= MaxDepth || trimmed.Length < 2 || trimmed[0] is not ('{' or '['))
        {
            return;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(trimmed.ToString());

            Visit(document.RootElement, null, found, depth + 1);
        }
        catch (JsonException)
        {
            // Most text that starts with a brace is not JSON; it was already fingerprinted whole.
        }
    }

    [GeneratedRegex("\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Singleline)]
    private static partial Regex DoubleQuoted();

    [GeneratedRegex("'([^']*)'", RegexOptions.Singleline)]
    private static partial Regex SingleQuoted();

    [GeneratedRegex("\\\\([\"\\\\`$])")]
    private static partial Regex Unescape();

    [GeneratedRegex(@"<<-?[ \t]*(['""]?)(?<tag>\w+)\1[^\n]*\n(?<body>.*?)\n[ \t]*\k<tag>[ \t]*(?:\r?\n|$)", RegexOptions.Singleline)]
    private static partial Regex HereDocument();

    [GeneratedRegex(@"@(['""])\r?\n(?<body>.*?)\r?\n\1@", RegexOptions.Singleline)]
    private static partial Regex HereString();
}
