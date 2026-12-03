using System.Xml.Linq;
using Theseus.Tests.Architecture;

namespace Theseus.Tests.Repository;

/// <summary>
/// Bring the window forward is on the menu bar (project-view AC 21; rubric R16), and says why when it cannot act, in a
/// tooltip shown on the disabled command. The project view's own button went in 1.1d (AC 16).
/// </summary>
[TestFixture]
public class ProjectWindowMarkupTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XName ShowOnDisabled = XName.Get("ToolTipService.ShowOnDisabled");

    private static XDocument Load(params string[] path) =>
        XDocument.Load(new SourceTree().AppFile(path));

    // Changed by 1.1d AC 16: the header's Bring window forward button is removed; View › Bring project window forward stays.
    [Test]
    public void TheProjectView_HasNoBringWindowForwardButton_ItIsOnTheViewMenuOnly()
    {
        XDocument view = Load("Views", "ProjectView.xaml");

        Assert.That(view.Descendants().Attributes().Select(attribute => attribute.Value),
            Has.None.Contains("BringProjectWindowForwardCommand"));
    }

    [Test]
    public void TheWindowMenu_HasBringProjectWindowForward_DisabledWithItsReasonWhenItCannot()
    {
        // A window command, so in Window beside Arrange windows (W32); disabled, not hidden, its tooltip saying why (W31).
        XElement item = Load("MainWindow.xaml").Descendants(Presentation + "MenuItem")
            .Single(element => (string?)element.Attribute("Header") == "Win_dow")
            .Descendants(Presentation + "MenuItem")
            .Single(element => (string?)element.Attribute("Command") == "{Binding BringProjectWindowForwardCommand}");

        Assert.That(item.Attribute("Visibility"), Is.Null);
        Assert.That((string?)item.Attribute("ToolTip"), Is.EqualTo("{Binding ProjectWindowTooltip}"));
        Assert.That((string?)item.Attribute(ShowOnDisabled), Is.EqualTo("True"));
    }
}
