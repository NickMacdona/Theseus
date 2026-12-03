using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Theseus.Tests.Architecture;

public sealed partial class EntryPointTests
{
    private readonly SourceTree _source = new();

    [Test]
    public void EveryExecutable_StartsFromAProgramClassWithAStaticMain()
    {
        List<string> refused = [];

        foreach (string project in _source.Projects.Where(IsExecutable))
        {
            IReadOnlyList<CSharpCode> files = new ProjectSources(project).Files;

            if (!files.Any(file => ProgramClass().IsMatch(file.Code) && StaticMain().IsMatch(file.Code)))
            {
                refused.Add($"{Path.GetFileName(project)} has no Program class with a static Main");
            }

            refused.AddRange(files.Where(file => !NamespaceDeclaration().IsMatch(file.Code))
                .Select(file => $"{file.RelativePath} declares no namespace, so it may hold top-level statements"));
        }

        Assert.That(refused, Is.Empty, "Entry points are a Program class with a static Main, never top-level statements");
    }

    private static bool IsExecutable(string project)
    {
        string file = Path.Combine(project, Path.GetFileName(project) + ".csproj");

        if (!File.Exists(file))
        {
            return false;
        }

        XDocument document = XDocument.Load(file);

        // A WPF application's Main is generated from App.xaml, so it can hold no top-level statements.
        return document.Descendants("OutputType").Any(element => element.Value.Contains("Exe", StringComparison.OrdinalIgnoreCase))
               && !document.Descendants("UseWPF").Any(element => element.Value.Equals("true", StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"\bclass\s+Program\b")]
    private static partial Regex ProgramClass();

    [GeneratedRegex(@"\bstatic\s+(async\s+)?[\w<>]+\s+Main\s*\(")]
    private static partial Regex StaticMain();

    [GeneratedRegex(@"^\s*namespace\s+[\w.]+", RegexOptions.Multiline)]
    private static partial Regex NamespaceDeclaration();
}
