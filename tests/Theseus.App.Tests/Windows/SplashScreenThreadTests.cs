using System.Xml.Linq;
using Theseus.Tests.Conventions;

namespace Theseus.Tests.Windows;

/// <summary>
/// The splash screen is drawn on its own thread. A style it takes from the application's theme leaves that style's shared
/// parts owned by the splash's thread, and the main window then fails to build the same control on its own thread.
/// </summary>
[TestFixture]
public sealed class SplashScreenThreadTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    private static readonly string[] Plain = ["Window", "StackPanel", "Image", "TextBlock"];

    [Test]
    public void The_splash_screen_holds_only_plain_elements_with_no_templated_control()
    {
        IEnumerable<string> names = Elements().Select(element => element.Name.LocalName).Distinct();

        Assert.That(names, Is.SubsetOf(Plain));
    }

    [Test]
    public void Every_element_of_the_splash_screen_but_its_panels_turns_the_application_style_off()
    {
        IEnumerable<string> styled = Elements()
            .Where(element => element.Name.LocalName != "StackPanel")
            .Where(element => (string?)element.Attribute("Style") != "{x:Null}")
            .Select(element => element.Name.LocalName).Distinct();

        Assert.That(styled, Is.Empty);
    }

    private static IEnumerable<XElement> Elements() =>
        XDocument.Load(LooseXaml.SourceFile("SplashWindow.xaml"))
            .Root!.DescendantsAndSelf()
            .Where(element => element.Name.Namespace == Presentation && !element.Name.LocalName.Contains('.', StringComparison.Ordinal));
}
