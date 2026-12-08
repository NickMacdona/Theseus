using System.Text.RegularExpressions;
using Theseus.Model.Projects;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Projects.Checks;

/// <summary>The method's one coding-rules file, which every review is given in full.</summary>
[TestFixture]
public class CodingRulesTests
{
    private static string RulesFile => File.ReadAllText(Path.Combine(new SourceTree().Root, "method", "coding-rules.md"));

    private static List<string> Headings => Regex.Matches(RulesFile, @"^## (.+?)\r?$", RegexOptions.Multiline)
        .Select(match => match.Groups[1].Value)
        .ToList();

    [TestCase("Naming and structure")]
    [TestCase("never a partial split")]
    [TestCase("never in a circle")]
    [TestCase("reads at a glance")]
    [TestCase("Behaviour lives with its state")]
    [TestCase("One type per file")]
    [TestCase("Explicit types")]
    [TestCase("Braces")]
    [TestCase("No regions")]
    [TestCase("Program class")]
    [TestCase("Comments")]
    public void TheRulesFile_HasARuleFor(string rule)
    {
        Assert.That(Headings, Has.Some.Contains(rule));
    }

    [Test]
    public void EveryRule_SaysWhyAndShowsTheShape()
    {
        string[] sections = Regex.Split(RulesFile, @"^## ", RegexOptions.Multiline).Skip(1).ToArray();

        Assert.That(sections, Has.Length.EqualTo(Headings.Count).And.Length.GreaterThanOrEqualTo(9));
        Assert.That(sections.Where(section => !Regex.IsMatch(section, @"^Why: ", RegexOptions.Multiline)), Is.Empty, "a rule without its reason");
        Assert.That(sections.Where(section => !section.Contains("```", StringComparison.Ordinal)), Is.Empty, "a rule without an example");
    }

    [Test]
    public void TheBuild_ShipsTheRulesFileAsItIsInTheKit()
    {
        Assert.That(new CodingRules().Text, Is.EqualTo(RulesFile.ReplaceLineEndings().Trim()));
    }

    [Test]
    public void EveryReview_IsGivenEveryRule()
    {
        string brief = new ReviewBrief("Build the login", @"C:\home\work\login", "main", 1, []).Text;

        Assert.That(Headings.Where(heading => !brief.Contains($"## {heading}", StringComparison.Ordinal)), Is.Empty);
    }
}
