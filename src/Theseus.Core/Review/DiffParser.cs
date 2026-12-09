using System.Globalization;
using System.Text.RegularExpressions;

namespace Theseus.Core.Review;

/// <summary>Reads git's own output: the NUL-separated changed-file listings and a unified diff.</summary>
public static partial class DiffParser
{
    /// <summary>The changed files of <c>diff --name-status -z</c>, with the counts of <c>diff --numstat -z</c>, ordered by path.</summary>
    public static IReadOnlyList<DiffFileEntry> ParseChanges(string nameStatus, string lineCounts)
    {
        ArgumentNullException.ThrowIfNull(nameStatus);
        ArgumentNullException.ThrowIfNull(lineCounts);

        Dictionary<string, (int? Added, int? Removed)> counts = ParseLineCounts(lineCounts);
        List<DiffFileEntry> entries = [];
        string[] tokens = nameStatus.Split('\0');
        int index = 0;

        while (index < tokens.Length && tokens[index].Length > 0)
        {
            string status = tokens[index++];
            bool twoPaths = status[0] is 'R' or 'C';

            if (index + (twoPaths ? 1 : 0) >= tokens.Length)
            {
                throw new FormatException($"git's changed-file listing ends inside the entry '{status}'.");
            }

            string? oldPath = twoPaths ? tokens[index++] : null;
            string path = tokens[index++];

            if (path.Length == 0 || oldPath is { Length: 0 })
            {
                throw new FormatException($"git's changed-file listing ends inside the entry '{status}'.");
            }

            (int? added, int? removed) = counts.GetValueOrDefault(path);
            bool binary = counts.ContainsKey(path) && added is null;

            entries.Add(status[0] switch
            {
                'A' => new DiffFileEntry(path, null, DiffFileStatus.Added, added, removed, binary),
                'D' => new DiffFileEntry(path, null, DiffFileStatus.Deleted, added, removed, binary),
                'R' => new DiffFileEntry(path, oldPath, DiffFileStatus.Renamed, added, removed, binary),
                'C' => new DiffFileEntry(path, null, DiffFileStatus.Added, added, removed, binary),
                _ => new DiffFileEntry(path, null, DiffFileStatus.Modified, added, removed, binary),
            });
        }

        return [.. entries.OrderBy(entry => entry.Path, StringComparer.Ordinal)];
    }

    /// <summary>The files of <c>ls-files --others -z</c>, as added files git does not track.</summary>
    public static IReadOnlyList<DiffFileEntry> ParseUntracked(string untracked)
    {
        ArgumentNullException.ThrowIfNull(untracked);

        return
        [
            .. untracked.Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Order(StringComparer.Ordinal)
                .Select(path => new DiffFileEntry(path, null, DiffFileStatus.Added, null, null, false, IsUntracked: true)),
        ];
    }

    /// <summary>Parses the unified diff of one file, keeping at most <paramref name="maxLines"/> diff lines.</summary>
    public static DiffBody ParseUnified(string diff, int maxLines)
    {
        ArgumentNullException.ThrowIfNull(diff);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxLines, 0);

        List<DiffHunk> hunks = [];
        List<DiffLine>? lines = null;
        string header = string.Empty;
        int hunkOld = 0;
        int hunkNew = 0;
        int oldLine = 0;
        int newLine = 0;
        int total = 0;
        int kept = 0;
        bool binary = false;

        // Splitting on the newline would leave one empty piece after the last line, which reads as an empty context line.
        foreach (string raw in (diff.EndsWith('\n') ? diff[..^1] : diff).Split('\n'))
        {
            string line = raw.EndsWith('\r') ? raw[..^1] : raw;
            Match start = HunkHeader().Match(line);

            if (start.Success)
            {
                Flush();
                header = line;
                hunkOld = oldLine = int.Parse(start.Groups[1].Value, CultureInfo.InvariantCulture);
                hunkNew = newLine = int.Parse(start.Groups[2].Value, CultureInfo.InvariantCulture);
                lines = [];

                continue;
            }

            if (lines is null)
            {
                binary |= line.StartsWith("Binary files ", StringComparison.Ordinal) || line == "GIT binary patch";

                continue;
            }

            if (line.StartsWith('\\'))
            {
                if (lines.Count > 0 && kept <= maxLines)
                {
                    lines[^1] = lines[^1] with { NoNewlineAtEnd = true };
                }

                continue;
            }

            if (line.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                Flush();
                lines = null;

                continue;
            }

            DiffLine? parsed = line.Length == 0
                ? new DiffLine(DiffLineKind.Context, oldLine++, newLine++, string.Empty)
                : line[0] switch
                {
                    ' ' => new DiffLine(DiffLineKind.Context, oldLine++, newLine++, line[1..]),
                    '+' => new DiffLine(DiffLineKind.Added, null, newLine++, line[1..]),
                    '-' => new DiffLine(DiffLineKind.Removed, oldLine++, null, line[1..]),
                    _ => null,
                };

            if (parsed is null)
            {
                continue;
            }

            total++;

            if (kept < maxLines)
            {
                lines.Add(parsed);
                kept++;
            }
        }

        Flush();

        return new DiffBody(hunks, binary, total, total > maxLines);

        void Flush()
        {
            if (lines is { Count: > 0 })
            {
                hunks.Add(new DiffHunk(header, hunkOld, hunkNew, lines));
            }

            lines = null;
        }
    }

    /// <summary>The diff of a file that has no earlier version: every line added.</summary>
    public static DiffBody AllAdded(string content, int maxLines)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxLines, 0);

        if (content.Length == 0)
        {
            return DiffBody.Empty;
        }

        bool endsWithNewline = content.EndsWith('\n');
        string[] pieces = content.Split('\n');
        int count = endsWithNewline ? pieces.Length - 1 : pieces.Length;
        List<DiffLine> lines = new(Math.Min(count, maxLines));

        for (int index = 0; index < count && index < maxLines; index++)
        {
            string text = pieces[index].EndsWith('\r') ? pieces[index][..^1] : pieces[index];

            lines.Add(new DiffLine(DiffLineKind.Added, null, index + 1, text, !endsWithNewline && index == count - 1));
        }

        return new DiffBody([new DiffHunk($"@@ -0,0 +1,{count} @@", 0, 1, lines)], false, count, count > maxLines);
    }

    /// <summary>A file's text as its lines, without line endings, as the diff numbers them from 1.</summary>
    public static IReadOnlyList<string> Lines(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        string[] pieces = content.Split('\n');
        int count = content.EndsWith('\n') || content.Length == 0 ? pieces.Length - 1 : pieces.Length;
        string[] lines = new string[count];

        for (int index = 0; index < count; index++)
        {
            lines[index] = pieces[index].EndsWith('\r') ? pieces[index][..^1] : pieces[index];
        }

        return lines;
    }

    // "added<TAB>removed<TAB>path<NUL>", or for a rename "added<TAB>removed<TAB><NUL>old<NUL>new<NUL>"; a binary file has "-" for both counts.
    private static Dictionary<string, (int? Added, int? Removed)> ParseLineCounts(string lineCounts)
    {
        Dictionary<string, (int? Added, int? Removed)> counts = new(StringComparer.Ordinal);
        string[] tokens = lineCounts.Split('\0');
        int index = 0;

        while (index < tokens.Length && tokens[index].Length > 0)
        {
            string[] parts = tokens[index++].Split('\t');

            if (parts.Length != 3)
            {
                throw new FormatException($"git's line counts hold '{string.Join('\t', parts)}', not two counts and a path.");
            }

            string path = parts[2];

            if (path.Length == 0)
            {
                if (index + 1 >= tokens.Length)
                {
                    throw new FormatException("git's line counts end inside a renamed entry.");
                }

                index++;
                path = tokens[index++];
            }

            counts[path] = (Count(parts[0]), Count(parts[1]));
        }

        return counts;
    }

    private static int? Count(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int count) ? count : null;

    [GeneratedRegex(@"^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@")]
    private static partial Regex HunkHeader();
}
