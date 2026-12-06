using System.Text.RegularExpressions;

namespace Theseus.Model.Method;

/// <summary>
/// Points a method file's relative links at the screen: a link to a file that has a page goes to that page, a link to
/// another method file opens it, and anything else is left as written.
/// </summary>
/// <param name="pages">The page each file is shown on, by path.</param>
/// <param name="files">Every file read, by path.</param>
public sealed partial class MethodLinks(IReadOnlyDictionary<string, string> pages, IReadOnlyCollection<string> files)
{
    /// <summary>The text with its relative links pointed at the screen.</summary>
    /// <param name="text">The Markdown.</param>
    /// <param name="from">The file it was read from, whose folder relative links start in.</param>
    public string Rewrite(string text, string from)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(from);

        string folder = from.Contains('/', StringComparison.Ordinal) ? from[..from.LastIndexOf('/')] : string.Empty;

        return Link().Replace(text, match =>
        {
            string target = match.Groups[1].Value;

            if (target.Contains(':', StringComparison.Ordinal) || target.StartsWith('#'))
            {
                return match.Value;
            }

            string path = Resolved(folder, target.Split('#')[0]);

            if (pages.TryGetValue(path, out string? page))
            {
                return $"]({MethodPage.Scheme}:{page})";
            }

            return files.Contains(path) ? $"]({MethodPage.FileScheme}:{path})" : match.Value;
        });
    }

    private static string Resolved(string folder, string target)
    {
        List<string> parts = [.. folder.Split('/', StringSplitOptions.RemoveEmptyEntries)];

        foreach (string part in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "..")
            {
                if (parts.Count > 0)
                {
                    parts.RemoveAt(parts.Count - 1);
                }
            }
            else if (part != ".")
            {
                parts.Add(part);
            }
        }

        return string.Join('/', parts);
    }

    [GeneratedRegex(@"\]\(([^)\s]+)\)")]
    private static partial Regex Link();
}
