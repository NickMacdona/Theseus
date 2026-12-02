using System.Xml.Linq;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Accessibility;

/// <summary>
/// A question's row in the band, the project view and the Waits window (Nigel, 2026-12-02: "Answer in your own words is
/// generally a last resort"): who asked under the question, its options as buttons, and answering in his own words as a
/// smaller link below them, never a button among them.
/// </summary>
[TestFixture]
public class QuestionRowMarkupTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XElement Template(string key, params string[] path) =>
        XDocument.Load(new SourceTree().AppFile(path)).Descendants(Presentation + "DataTemplate")
            .Single(each => (string?)each.Attribute(Xaml + "Key") == key);

    private static IEnumerable<object[]> Rows() =>
    [
        ["WaitLine", new[] { "Views", "ProjectView.xaml" }],
        ["QuestionRow", new[] { "WaitsWindow.xaml" }],
    ];

    [TestCaseSource(nameof(Rows))]
    public void TheRow_SaysWhoAsked(string key, string[] path)
    {
        XElement row = Template(key, path);

        Assert.That(row.Descendants().Any(each => (string?)each.Attribute("Text") is "{Binding AskedBy}" or "{Binding AskedBy, Mode=OneWay}"), Is.True);
    }

    [TestCaseSource(nameof(Rows))]
    public void TheRow_ListsItsChoicesAsButtons_ThenItsOwnWordsAnswerAsALinkBelowThem(string key, string[] path)
    {
        XElement row = Template(key, path);
        List<XElement> elements = [.. row.Descendants()];
        XElement choices = elements.Single(each => (string?)each.Attribute("ItemsSource") == "{Binding Choices}");
        XElement ownWords = elements.Single(each => (string?)each.Attribute(Xaml + "Name") == "OwnWordsLink");

        Assert.That(elements.IndexOf(ownWords), Is.GreaterThan(elements.IndexOf(choices)), "below the options");
        Assert.That((string?)ownWords.Attribute("Style"), Does.Contain("LinkButton"), "a link, not a button among them");
        Assert.That((string?)ownWords.Attribute("IsDefault"), Is.Null.Or.EqualTo("False"));
        Assert.That(elements.Any(each => (string?)each.Attribute("ItemsSource") == "{Binding Answers}"), Is.False,
            "the own-words answer is not drawn again among the buttons");
    }
}
