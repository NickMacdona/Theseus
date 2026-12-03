using System.Xml.Linq;
using Theseus.Model.Kanban;
using Theseus.Model.Projects;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Conventions;

/// <summary>
/// The kanban's kinds and columns stay complete as they grow: every kind of card has its stripe colour and a filter
/// toggle (the toggles are made from <see cref="PieceKind"/>, so this holds the stripe), and every column has its icon,
/// its colour in each theme, and a trigger that draws it.
/// </summary>
[TestFixture]
public class KanbanKindsAndStagesTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Test]
    public void EveryKind_HasAStripeColour_TheFirstKindBeingTheDefault()
    {
        XElement stripe = Style("KindStripe");
        HashSet<string> triggered = Triggers(stripe).ToHashSet(StringComparer.Ordinal);
        string defaulted = ((string?)stripe.Elements(Presentation + "Setter").Single().Attribute("Value"))!;

        Assert.That(Enum.GetValues<PieceKind>().Where(kind => !triggered.Contains(kind.ToString()) && !defaulted.Contains($"Kind{kind}Brush", StringComparison.Ordinal)),
            Is.Empty, "each kind needs a DataTrigger in KindStripe, or to be its default");
    }

    [Test]
    public void EveryColumn_HasAnIcon_AColourInEachTheme_AndTriggersForItsIconAndBand()
    {
        List<XDocument> themes = new[] { "StateColours.Light.xaml", "StateColours.Dark.xaml", "StateColours.HighContrast.xaml" }
            .Select(name => XDocument.Load(Path.Combine(AppRoot(), "Themes", name))).ToList();

        Assert.Multiple(() =>
        {
            foreach (KanbanColumn column in KanbanColumns.All)
            {
                Assert.That(KanbanColumns.Glyph(column), Has.Length.EqualTo(1), $"{column}'s icon");

                foreach (XDocument? theme in themes)
                {
                    Assert.That(theme.Descendants().Any(element => (string?)element.Attribute(Xaml + "Key") == $"Stage{column}Brush"), Is.True,
                        $"Stage{column}Brush in {theme.BaseUri}");
                }

                Assert.That(Triggers(Style("StageIcon")), Does.Contain(column.ToString()), $"StageIcon for {column}");
                Assert.That(Triggers(Style("StageBand")), Does.Contain(column.ToString()), $"StageBand for {column}");
            }
        });
    }

    private static IEnumerable<string> Triggers(XElement style) =>
        style.Descendants(Presentation + "DataTrigger").Select(trigger => (string?)trigger.Attribute("Value")).OfType<string>();

    private static XElement Style(string key) =>
        XDocument.Load(Path.Combine(AppRoot(), "Views", "KanbanView.xaml")).Descendants(Presentation + "Style")
            .Single(style => (string?)style.Attribute(Xaml + "Key") == key);

    private static string AppRoot() => new SourceTree().App;
}
