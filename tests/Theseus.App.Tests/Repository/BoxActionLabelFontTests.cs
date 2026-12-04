using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Theseus.App.ViewModels;
using Theseus.App.Views;

namespace Theseus.Tests.Repository;

/// <summary>
/// A project box's action with no icon is drawn as words, in the text font, under the Fluent theme the board runs in as
/// well as without it; drawn in the icon font, every letter shows as an empty box.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class BoxActionLabelFontTests
{
    private static readonly Uri Fluent = new("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.xaml");
    private static readonly Uri Interactive = new("pack://application:,,,/Theseus;component/Themes/Interactive.xaml");

    [TestCase(true)]
    [TestCase(false)]
    public void AnActionWithNoIcon_DrawsItsLabelInTheTextFont_NotTheIconFont(bool underFluent)
    {
        ContentControl action = new()
        {
            ContentTemplate = (DataTemplate)new ProjectView().Resources["BoxAction"],
            Content = new PieceActionViewModel("Start Verify: a piece again", () => { }, toolTip: "Starts its check again."),
        };
        Border host = new() { Child = action };
        if (underFluent)
        {
            host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = Fluent });
        }

        host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = Interactive });
        host.Measure(new Size(800, 100));
        host.Arrange(new Rect(0, 0, 800, 100));
        host.UpdateLayout();
        TextBlock label = Descendants<TextBlock>(host).Single(text => text.Text == "Start Verify: a piece again");

        Assert.That(label.FontFamily.Source, Is.EqualTo("Segoe UI"));
    }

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
