using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;

namespace Theseus.Tests.Conventions;

/// <summary>
/// A menu opened from an icon button draws its words in the text font under the Fluent theme the board runs in, as well
/// as without it; in the button's icon font every letter is an empty square.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class IconButtonMenuFontTests
{
    private static Uri Fluent => new("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.xaml");
    private static Uri Interactive => new("pack://application:,,,/Theseus;component/Themes/Interactive.xaml");
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [TestCase("ToolIcon", true)]
    [TestCase("ToolIcon", false)]
    [TestCase("ToolButton", true)]
    [TestCase("ToolButton", false)]
    public void AMenuOpenedFromAnIconButton_DrawsItsWordsInTheTextFont(string style, bool underFluent)
    {
        Border host = new();
        if (underFluent)
        {
            host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = Fluent });
        }

        host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = Interactive });
        MenuItem archive = new() { Header = "Archive" };
        ContextMenu menu = new() { Items = { archive } };
        Button button = new() { Content = "", ContextMenu = menu };
        host.Child = button;
        button.Style = (Style)host.FindResource(style);
        Window window = new() { Content = host, Width = 300, Height = 200, ShowActivated = false, WindowStyle = WindowStyle.None };

        try
        {
            window.Show();
            menu.PlacementTarget = button;
            menu.IsOpen = true;
            menu.UpdateLayout();
            TextBlock words = Descendants<TextBlock>(archive).Single(text => text.Text == "Archive");

            Assert.That(words.FontFamily.Source, Does.Not.Contain("Icons").And.Not.Contain("MDL2"), $"drawn in {words.FontFamily.Source}");
        }
        finally
        {
            menu.IsOpen = false;
            window.Close();
        }
    }

    [Test]
    public void EveryButtonStyleThatSetsTheIconFont_GivesItsMenuTheTextFont_ItselfOrByWhatItIsBasedOn()
    {
        string root = LooseXaml.SourceFile();
        List<(string File, XElement Style)> buttonStyles = [.. Directory.EnumerateFiles(root, "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                           && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(path => XDocument.Load(path).Descendants(Presentation + "Style")
                .Where(style => (string?)style.Attribute("TargetType") is "Button" or "ButtonBase")
                .Select(style => (Path.GetFileName(path), style)))];
        HashSet<string> covered = [.. buttonStyles.Where(entry => SetsMenuFont(entry.Style)).Select(entry => (string?)entry.Style.Attribute(Xaml + "Key") ?? "")];

        foreach ((string file, XElement style) in buttonStyles.Where(entry => SetsIconFont(entry.Style)))
        {
            Assert.That(SetsMenuFont(style) || covered.Contains(BasedOnKey(style) ?? ""), Is.True,
                $"{file} {(string?)style.Attribute(Xaml + "Key") ?? "(unkeyed)"}: its menus take the text font");
        }
    }

    private static bool SetsIconFont(XElement style) => style.Elements(Presentation + "Setter").Any(setter => (string?)setter.Attribute("Property") == "FontFamily"
        && ((string?)setter.Attribute("Value"))?.Contains("SymbolThemeFontFamily", StringComparison.Ordinal) == true);

    private static bool SetsMenuFont(XElement style) =>
        style.Elements(Presentation + "Setter").Any(setter => (string?)setter.Attribute("Property") == "controls:IconButtonMenu.UsesTextFont");

    private static string? BasedOnKey(XElement style) =>
        ((string?)style.Attribute("BasedOn"))?.Replace("{StaticResource", "", StringComparison.Ordinal).Trim('}', ' ');

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                yield return match;
            }

            foreach (T descendant in Descendants<T>(child))
            {
                yield return descendant;
            }
        }
    }
}
