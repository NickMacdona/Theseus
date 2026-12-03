using System.Windows;
using System.Windows.Controls;
using Theseus.App;
using Theseus.App.ViewModels;
using Theseus.Model.Proposals;

namespace Theseus.Tests.Repository;

/// <summary>
/// The proposal dialog's buttons as WPF lays them out: no access-key underscore drawn as text, and Windows order, together
/// at the bottom right with the default first and Close last (walkthrough row 46; A7).
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ProposalWindowLayoutTests
{
    private static ProposalWindow Window()
    {
        ProposalWindowViewModel model = new ProposalWindowViewModel(
            new WorkstreamProposal("pr-1", ProposalStatus.Pending, "auth-research", "s",
                new ProposalRequest("Cache spike", "brief.md", true, null, "A verdict.", [], null), [], DateTimeOffset.UnixEpoch),
            "Auth research", "# Brief\n", _ => null, _ => null, (_, _) => null);
        ProposalWindow window = new ProposalWindow(model);

        // Under the Fluent theme, as the app runs (ThemeApplier): the default theme draws access keys, Fluent's did not.
        foreach (string? source in new[] { "Fluent.xaml", "Fluent.Light.xaml" })
        {
            window.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/{source}"),
            });
        }

        FrameworkElement content = (FrameworkElement)window.Content;

        content.Measure(new Size(860, 720));
        content.Arrange(new Rect(0, 0, 860, 720));
        content.UpdateLayout();

        return window;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (int index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(parent, index);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T inner in Descendants<T>(child))
            {
                yield return inner;
            }
        }
    }

    [TestCase("ApproveButton", "Approve")]
    [TestCase("RejectButton", "Reject…")]
    public void AButton_DrawsItsAccessKey_NotAnUnderscore(string name, string label)
    {
        // The Approve button had the CommandButton style, whose template drew "_Approve" as text (walkthrough row 46).
        Button button = (Button)Window().FindName(name);
        AccessText? accessText = Descendants<AccessText>(button).SingleOrDefault();

        Assert.That(Descendants<TextBlock>(button).Select(text => text.Text), Has.None.Contains("_"));
        Assert.That(accessText?.Text, Is.EqualTo("_" + label), "the label is an access key, Alt+" + label[0]);
    }

    [Test]
    public void CommandButton_DrawsAnAccessKey_NotAnUnderscore()
    {
        ResourceDictionary resources = new ResourceDictionary { Source = new Uri("pack://application:,,,/Theseus;component/Themes/Interactive.xaml") };
        Button button = new Button { Content = "_Go", Style = (Style)resources["CommandButton"] };
        Border host = new Border { Child = button };

        host.Measure(new Size(200, 50));
        host.Arrange(new Rect(0, 0, 200, 50));
        host.UpdateLayout();

        Assert.That(Descendants<TextBlock>(button).Select(text => text.Text), Has.None.Contains("_"));
        Assert.That(Descendants<AccessText>(button).Single().Text, Is.EqualTo("_Go"));
    }

    [Test]
    public void TheButtons_AreTogetherAtTheRight_DefaultFirst_CloseLast()
    {
        ProposalWindow window = Window();
        FrameworkElement content = (FrameworkElement)window.Content;
        List<Button> buttons = new[] { "ApproveButton", "RejectButton", "CloseButton" }.Select(name => (Button)window.FindName(name)).ToList();
        List<double> lefts = buttons.Select(button => button.TranslatePoint(new Point(0, 0), content).X).ToList();
        double closeRight = lefts[2] + buttons[2].ActualWidth;

        Assert.Multiple(() =>
        {
            Assert.That(lefts, Is.Ordered, "Approve, Reject…, Close, left to right");
            Assert.That(buttons[0].IsDefault, Is.True, "Approve is the default");
            Assert.That(buttons[2].IsCancel, Is.True);
            Assert.That(content.ActualWidth - 16 - closeRight, Is.LessThan(1), "Close ends at the right margin");
            Assert.That(lefts[2] - lefts[0], Is.LessThan(400), "together, not spread across the width");
        });
    }
}
