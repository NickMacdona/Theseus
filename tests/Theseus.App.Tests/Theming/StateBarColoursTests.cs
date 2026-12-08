using System.Windows.Media;
using System.Xml.Linq;
using Theseus.App.Controls;
using Theseus.Model.Projects;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Theming;

/// <summary>
/// The status bar beside each phase and objective row has a colour for every state in light, dark and high contrast, is
/// a non-text mark that reaches 3:1 on the page, and is drawn on phase and objective rows only, never on criteria.
/// </summary>
[TestFixture]
public class StateBarColoursTests
{
    private const double NonText = 3.0;

    private static readonly string[] Dictionaries = ["StateColours.Light.xaml", "StateColours.Dark.xaml", "StateColours.HighContrast.xaml"];

    private static readonly (string File, string[] Pages)[] Pages =
    [
        ("StateColours.Light.xaml", ["#FFFFFF", "#F3F3F3"]),
        ("StateColours.Dark.xaml", ["#2B2B2B", "#202020"]),
    ];

    private static IEnumerable<TestCaseData> EveryMarkInEveryTheme() =>
        from file in Dictionaries
        from mark in Enum.GetValues<RollupMark>()
        select new TestCaseData(file, mark).SetArgDisplayNames(file, mark.ToString());

    private static IEnumerable<TestCaseData> EveryBarOnEveryPage() =>
        from theme in Pages
        from page in theme.Pages
        from mark in Enum.GetValues<RollupMark>()
        select new TestCaseData(theme.File, mark, page).SetArgDisplayNames(theme.File, mark.ToString(), page);

    [TestCaseSource(nameof(EveryMarkInEveryTheme))]
    public void EveryState_HasABarColour_InEveryTheme(string file, RollupMark mark)
    {
        Assert.That(ThemeFiles.Entries(file).Keys, Does.Contain(new StateBarColour(mark).Key));
    }

    [TestCaseSource(nameof(EveryBarOnEveryPage))]
    public void EveryBar_ReachesThreeToOne_OnThePage(string file, RollupMark mark, string page)
    {
        Color bar = ThemeFiles.Colours(file)[new StateBarColour(mark).Key];

        Assert.That(ThemeFiles.Contrast(bar, ThemeFiles.Parse(page)), Is.GreaterThanOrEqualTo(NonText));
    }

    [Test]
    public void UnderWay_AndWaitingForYou_StandApart_FromDoneAndWhatIsToCome()
    {
        string[] keys = [.. new[] { RollupMark.UnderWay, RollupMark.WaitingForYou, RollupMark.Done, RollupMark.Next }.Select(mark => new StateBarColour(mark).Key)];

        Assert.That(keys, Is.Unique);
    }

    [Test]
    public void Done_UsesTheQuietColour_NotTheDoneChipsColour()
    {
        Assert.That(new StateBarColour(RollupMark.Done).Key, Is.EqualTo("StateDoneQuietBrush"));
    }

    [TestCase("PhaseHeadingViewModel", "PhaseBar")]
    [TestCase("ObjectiveHeadingViewModel", "ObjectiveBar")]
    public void EveryPhaseAndObjectiveRow_HasItsBar(string template, string bar)
    {
        Assert.That(Bars(Template(template)), Is.EqualTo(new[] { bar }));
    }

    [Test]
    public void CriteriaRows_HaveNoBar()
    {
        XElement criterion = View().Descendants(ThemeFiles.Presentation + "DataTemplate")
            .Single(element => (string?)element.Attribute(ThemeFiles.Xaml + "Key") == "CriterionLine");

        Assert.That(Bars(criterion), Is.Empty);
    }

    private static XDocument View() => XDocument.Load(Path.Combine(new SourceTree().App, "Views", "ProjectView.xaml"));

    private static XElement Template(string type) => View().Descendants(ThemeFiles.Presentation + "DataTemplate")
        .Single(element => ((string?)element.Attribute("DataType"))?.EndsWith(type + "}", StringComparison.Ordinal) == true);

    private static string[] Bars(XElement element) =>
        [.. element.Descendants().Where(each => each.Name.LocalName == nameof(StateBar)).Select(each => (string?)each.Attribute(ThemeFiles.Xaml + "Name") ?? string.Empty)];
}
