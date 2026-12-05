using System.Text.RegularExpressions;
using System.Xml.Linq;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Repository;

/// <summary>
/// The rebuilt project view's markup (1.1d AC 16, 22, 25, 29, 35 and the state colours): back to the board by ← Board,
/// Alt+Left and the View menu, never by Esc; the legend; the stage menu; the splitter; every resource the view needs
/// defined in the view; and no word a user should not see.
/// </summary>
[TestFixture]
public partial class ProjectViewRedesignMarkupTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XDocument Load(params string[] path) =>
        XDocument.Load(new SourceTree().AppFile(path));

    private static XDocument View() => Load("Views", "ProjectView.xaml");

    private static XElement Named(XDocument document, string name) =>
        document.Descendants().Single(element => (string?)element.Attribute(Xaml + "Name") == name);

    [Test]
    public void BackToTheBoard_IsTheButton_AltLeft_AndTheViewMenu_AndEscIsNotBack()
    {
        XDocument window = Load("MainWindow.xaml");
        List<XElement> bindings = window.Descendants(Presentation + "KeyBinding").ToList();
        Assert.That(View().Descendants().Attributes("Name").Select(name => name.Value), Has.No.Member("BackButton"),
            "the toolbar's one toggle replaces the view's Board button (project-view-as-tabs AC 5)");
        Assert.That((string?)bindings.Single(binding => (string?)binding.Attribute("Gesture") == "Alt+Left").Attribute("Command"),
            Is.EqualTo("{Binding GoBackCommand}"), "Alt+Left is Back now; Board leaves directly (1.1f I46, replacing 1.1d AC 16)");
        Assert.That((string?)bindings.Single(binding => (string?)binding.Attribute("Gesture") == "Alt+Right").Attribute("Command"),
            Is.EqualTo("{Binding GoForwardCommand}"));
        Assert.That(window.Descendants(Presentation + "MenuItem").Single(item => (string?)item.Attribute("Header") == "Back to th_e board")
            .Attribute("InputGestureText"), Is.Null);
        Assert.That((string?)window.Descendants(Presentation + "MenuItem").Single(item => (string?)item.Attribute(Xaml + "Name") == "ProjectViewMenu")
            .Attribute("InputGestureText"), Is.EqualTo("Ctrl+B"), "the toolbar's toggle, Ctrl+B (project-view-as-tabs AC 5)");
        Assert.That((string?)window.Descendants(Presentation + "MenuItem").Single(item => (string?)item.Attribute("Header") == "Bac_k")
            .Attribute("InputGestureText"), Is.EqualTo("Alt+Left"), "listed in View, where a user looks for it (C14, G55)");
        Assert.That((string?)View().Descendants(Presentation + "KeyBinding").Single(binding => (string?)binding.Attribute("Key") == "Escape")
            .Attribute("Command"), Is.EqualTo("{Binding ClearSelectionCommand}"), "Esc in the view clears the selection");
        Assert.That((string?)bindings.Single(binding => (string?)binding.Attribute("Gesture") == "Escape").Attribute("Command"),
            Is.EqualTo("{Binding ClearSelectionCommand}"), "the window's Esc, which ProjectViewHost routes to the view first");
    }

    [Test]
    public void TheView_TakesFocus_WhenClickedAnywhere()
    {
        XElement root = View().Root!;

        Assert.That((string?)root.Attribute("Focusable"), Is.EqualTo("True"));
        Assert.That((string?)root.Attribute("PreviewMouseDown"), Is.EqualTo("OnPreviewMouseDown"));
    }

    [Test]
    public void TheBreadcrumbAndTheTrunkFooter_AreGone()
    {
        List<string> values = View().Descendants().Attributes().Select(attribute => attribute.Value).ToList();

        Assert.That(values, Has.None.EqualTo("BoardCrumb").And.None.Contains("MainPullRequestText"));
    }

    [Test]
    public void TheLegend_EndsWithTheReportBackMark_AndDrawsNoLines()
    {
        // A round's pieces sit under their states' headings, so no hand-over line is drawn to explain.
        XElement legend = Named(View(), "Legend");
        List<string?> words = legend.Descendants(Presentation + "TextBlock").Select(text => (string?)text.Attribute("Text"))
            .Where(text => text is not null && !text.StartsWith('{')).ToList();

        Assert.That(words, Is.EqualTo(new[] { "↩ Reported back" }), "sentence case (A21)");
        Assert.That(legend.Descendants(Presentation + "Line"), Is.Empty);
    }

    [Test]
    public void AStageButton_HasItsMenu_PropertiesInBold()
    {
        XElement stage = Named(View(), "Stage");
        XElement menu = stage.Descendants(Presentation + "ContextMenu").Single();
        XElement style = View().Descendants(Presentation + "Style").Single(each => (string?)each.Attribute(Xaml + "Key") == "StageMenuItem");

        Assert.That((string?)menu.Attribute("ItemsSource"), Is.EqualTo("{Binding MenuEntries}"));
        Assert.That(style.Descendants(Presentation + "DataTrigger").Single().Attribute("Binding")!.Value, Is.EqualTo("{Binding IsDefault}"));
    }

    [Test]
    public void TheSplitter_IsEightPixels_WithItsCursorTooltipAndHandlers()
    {
        XElement splitter = Named(View(), "Splitter");

        Assert.That((string?)splitter.Attribute("Width"), Is.EqualTo("8"), "an 8 epx hit area (W38)");
        Assert.That((string?)splitter.Attribute("Cursor"), Is.EqualTo("SizeWE"));
        Assert.That((string?)splitter.Attribute("ToolTip"), Is.EqualTo("Drag to resize; double-click to reset."), "a sentence ends with a full stop (W20)");
        Assert.That((string?)splitter.Attribute("DragCompleted"), Is.EqualTo("OnSplitterDragCompleted"));
        Assert.That((string?)splitter.Attribute("MouseDoubleClick"), Is.EqualTo("OnSplitterDoubleClick"));
        Assert.That((string?)Named(View(), "PaneColumn").Attribute("MinWidth"), Is.EqualTo("260"));
    }

    [Test]
    public void EveryStaticResource_TheViewUses_IsDefinedInTheView()
    {
        XDocument view = View();
        // The view's own keys, and those of the shared dictionaries it merges itself (1.1e AC 6b), which load in tests too.
        HashSet<string> keys = view.Descendants().Append(Load("Themes", "Interactive.xaml").Root!).SelectMany(element => element.DescendantsAndSelf())
            .Select(element => (string?)element.Attribute(Xaml + "Key")).OfType<string>().ToHashSet();
        List<string> used = view.Descendants().Attributes()
            .SelectMany(attribute => StaticResource().Matches(attribute.Value).Select(match => match.Groups["key"].Value))
            .Distinct()
            .ToList();

        Assert.That(used, Is.Not.Empty);
        Assert.That(used.Where(key => !keys.Contains(key)), Is.Empty, "the tests load the view without App.xaml's resources");
    }

    [Test]
    public void NoTextTheViewShows_SaysSlugOrWorkItem()
    {
        IEnumerable<string> shown = View().Descendants().Attributes()
            .Where(attribute => attribute.Name.LocalName is "Text" or "Content" or "ToolTip" or "Header")
            .Select(attribute => attribute.Value);

        Assert.That(shown, Has.None.Match("(?i)slug|work item"));
    }

    [Test]
    public void TheStateColours_HaveALightAndADarkValueForEveryState()
    {
        Dictionary<string, string> light = Colours("StateColours.Light.xaml");
        Dictionary<string, string> dark = Colours("StateColours.Dark.xaml");

        Assert.That(dark.Keys, Is.EquivalentTo(light.Keys));
        Assert.That(new[] { "Done", "Waiting", "Busy", "Stuck", "Holdouts", "ToDo" }.Select(state => light[$"State{state}Brush"]),
            Is.EqualTo(new[] { "#1e6b40", "#8a5a10", "#2563c9", "#b0342a", "#7a4cb8", "#5f6b67" }));
        Assert.That(new[] { "Done", "Waiting", "Busy", "Stuck", "Holdouts", "ToDo" }.Select(state => dark[$"State{state}SoftBrush"]),
            Is.EqualTo(new[] { "#183026", "#33281a", "#1a2640", "#3a1f1c", "#2a2238", "#222a27" }));
        Assert.That((light["ConnectorBrush"], dark["ConnectorBrush"]), Is.EqualTo(("#6b7672", "#8d9994")));
        Assert.That(Load("App.xaml").Descendants(Presentation + "ResourceDictionary").Select(each => (string?)each.Attribute("Source")),
            Does.Contain("Themes/StateColours.Light.xaml"));
    }

    private static Dictionary<string, string> Colours(string file) =>
        Load("Themes", file).Descendants(Presentation + "SolidColorBrush")
            .ToDictionary(brush => (string)brush.Attribute(Xaml + "Key")!, brush => (string)brush.Attribute("Color")!);

    [GeneratedRegex(@"\{StaticResource (?<key>[A-Za-z]+)\}")]
    private static partial Regex StaticResource();
}
