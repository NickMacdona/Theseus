using System.Text.RegularExpressions;

namespace Theseus.Tests.Architecture;

/// <summary>The method's coding rules that no analyzer refuses, refused here over every source file and test.</summary>
public sealed partial class CodingRuleTests
{
    private readonly SourceTree _source = new();

    private IEnumerable<CSharpCode> EveryFile => _source.Projects.Concat(_source.TestProjects)
        .SelectMany(project => new ProjectSources(project).Files);

    [Test]
    public void NoFile_HoldsARegion()
    {
        Assert.That(EveryFile.Where(file => Region().IsMatch(file.Code)).Select(file => file.RelativePath), Is.Empty,
            "No regions: a file that needs them is split into well-named types");
    }

    [Test]
    public void EveryFile_DeclaresOneTopLevelType()
    {
        List<string> crowded = EveryFile
            .Select(file => (file.RelativePath, Types: TopLevelTypes(file.Code)))
            .Where(file => file.Types > 1)
            .Select(file => $"{file.RelativePath} declares {file.Types} types")
            .ToList();

        Assert.That(crowded, Is.Empty, "One type per file, the file named after it");
    }

    [Test]
    public void TheTopLevelTypeCount_FindsEachKindOfDeclaration_AndNoNestedOne()
    {
        string code = string.Join("\n",
            "public sealed class A", "{", "    private sealed class Nested { }", "}",
            "internal record B(int Value);", "public interface IC { }", "public enum D { One }", "file static class E { }",
            "public readonly record struct F(int Value);", "public delegate void G();", "[Serializable] public class H { }");

        Assert.That(TopLevelTypes(code), Is.EqualTo(8));
    }

    [Test]
    public void TheTopLevelTypeCount_FindsTypesInABlockNamespace()
    {
        string code = string.Join("\n",
            "namespace Sample", "{", "    public sealed class A", "    {", "        private sealed class Nested { }", "    }", "",
            "    public sealed class B { }", "}");

        Assert.That(TopLevelTypes(code), Is.EqualTo(2));
    }

    private static int TopLevelTypes(string code)
    {
        List<int> indents = TypeDeclaration().Matches(code).Select(match => match.Groups["indent"].Length).ToList();

        return indents.Count == 0 ? 0 : indents.Count(indent => indent == indents.Min());
    }

    [GeneratedRegex(@"^[ \t]*#\s*region\b", RegexOptions.Multiline)]
    private static partial Regex Region();

    [GeneratedRegex(@"^(?<indent>[ \t]*)(?:\[[^\]\r\n]*\][ \t]*)*(?:(?:public|internal|protected|private|file|sealed|static|abstract|readonly|partial|ref|unsafe|new)\s+)*(?:class|record|struct|interface|enum|delegate)\s", RegexOptions.Multiline)]
    private static partial Regex TypeDeclaration();
}
