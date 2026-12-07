using System.Text.RegularExpressions;

namespace Theseus.Tests.Architecture;

/// <summary>
/// Theseus is used by people other than its author, and what it shows them or tells the sessions it launches must
/// never address them by the author's name. Only the authorship lines and the repository's address may carry it.
/// </summary>
public sealed partial class OwnerNameTests
{
    private static readonly string[] Folders = ["method", "plugin", ".agents", "tools", "src"];

    private static readonly string[] TextExtensions = [".md", ".yaml", ".yml", ".js", ".json", ".sh", ".ps1", ".cs", ".xaml", ".txt", ".html", ".css"];

    private static readonly string[] SourceExtensions = [".cs", ".xaml"];

    private readonly SourceTree _source = new();

    [Test]
    public void NothingShippedOrSaidToASession_NamesTheAuthor()
    {
        string[] authorship =
        [
            Relative(Path.Combine(_source.App, "AboutWindow.xaml")),
            Relative(Path.Combine(_source.Core, "Updates", "AuthenticodeSignature.cs")),
        ];
        List<string> offenders = new List<string>();

        foreach (string folder in Folders)
        {
            string[] extensions = folder == "src" ? SourceExtensions : TextExtensions;

            foreach (string path in Directory.EnumerateFiles(Path.Combine(_source.Root, folder), "*", SearchOption.AllDirectories))
            {
                string relative = Relative(path);

                if (!extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) || IsBuildOutput(relative))
                {
                    continue;
                }

                offenders.AddRange(Offences(relative, File.ReadAllLines(path), authorship.Contains(relative, StringComparer.Ordinal)));
            }
        }

        Assert.That(offenders, Is.Empty, "Say \"the user\" to a session and \"the owner\" elsewhere, never the author's name");
    }

    private string Relative(string path) => Path.GetRelativePath(_source.Root, path).Replace('\\', '/');

    private static IEnumerable<string> Offences(string relative, string[] lines, bool authorship)
    {
        for (int index = 0; index < lines.Length; index++)
        {
            string line = Allowed().Replace(lines[index], string.Empty);

            if (authorship)
            {
                line = line.Replace("Nigel Basel", string.Empty, StringComparison.Ordinal);
            }

            if (line.Contains("nigel", StringComparison.OrdinalIgnoreCase))
            {
                yield return $"{relative}:{index + 1}";
            }
        }
    }

    private static bool IsBuildOutput(string relative)
    {
        string[] parts = relative.Split('/');

        return parts.Contains("bin") || parts.Contains("obj") || parts.Contains("node_modules");
    }

    [GeneratedRegex("nigelbasel|nigel/", RegexOptions.IgnoreCase)]
    private static partial Regex Allowed();
}
