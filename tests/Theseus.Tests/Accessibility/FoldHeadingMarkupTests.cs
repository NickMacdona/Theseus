using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace Theseus.Tests.Accessibility;

/// <summary>
/// A heading that folds its section shows open and shut by its arrow alone, never lit in the accent colour as a toolbar
/// toggle is (1.6b follow-up: Later showed in the accent colour when open).
/// </summary>
[TestFixture]
public class FoldHeadingMarkupTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Test]
    public void Waits_LaterHeading_IsAFoldHeading()
    {
        var later = XDocument.Load(Path.Combine(AppRoot(), "WaitsWindow.xaml")).Descendants(Presentation + "ToggleButton")
            .Single(toggle => (string?)toggle.Attribute(Xaml + "Name") == "LaterToggle");

        Assert.That((string?)later.Attribute("Style"), Is.EqualTo("{DynamicResource FoldHeading}"));
    }

    [Test]
    public void AFoldHeading_DoesNotChangeItsLookWhenOpen()
    {
        var style = XDocument.Load(Path.Combine(AppRoot(), "Themes", "Interactive.xaml")).Descendants(Presentation + "Style")
            .Single(each => (string?)each.Attribute(Xaml + "Key") == "FoldHeading");

        Assert.That(style.Descendants(Presentation + "Trigger").Select(trigger => (string?)trigger.Attribute("Property")),
            Has.None.Contains("IsChecked"));
        Assert.That(style.ToString(), Does.Not.Contain("Accent"));
    }

    private static string AppRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "..", "src", "Theseus.App"));
}
