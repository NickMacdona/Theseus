using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Theseus.App;
using Theseus.App.ViewModels;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ClarityFixtures;

namespace Theseus.Tests.Repository;

/// <summary>
/// The Records window as WPF lays it out: its commands in one bar at the top, Preview and Source a selector bar, Open in
/// editor and Open folder toolbar buttons, no button at the bottom and no link beside it (walkthrough row 42).
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class RecordsWindowLayoutTests
{
    private TestProjectsFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = TestProjectsFolder.Create();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void TheCommands_AreOneBarAtTheTop_AboveTheDocument()
    {
        RecordsViewModel model = new RecordsViewModel(Named(BymPieces(_folder), "bym-mcp-identity"), "Plan", _ => { });
        RecordsWindow window = new RecordsWindow(model);
        FrameworkElement content = (FrameworkElement)window.Content;
        content.Measure(new Size(1000, 720));
        content.Arrange(new Rect(0, 0, 1000, 720));
        content.UpdateLayout();
        double Top(string name) => ((FrameworkElement)window.FindName(name)).TranslatePoint(new Point(0, 0), content).Y;
        double entries = Top("Entries");

        Assert.Multiple(() =>
        {
            foreach (string? name in new[] { "PreviewTab", "SourceTab", "OpenInEditor", "OpenFolder" })
            {
                Assert.That(Top(name), Is.LessThan(entries), $"{name} is above the document");
            }

            Assert.That(window.FindName("PreviewTab"), Is.InstanceOf<RadioButton>(), "a selector bar, not links");
            Assert.That(((RadioButton)window.FindName("PreviewTab")).IsChecked, Is.True);
            Assert.That(((Button)window.FindName("OpenFolder")).Style, Is.SameAs(((Button)window.FindName("OpenInEditor")).Style), "both toolbar buttons");
        });

        model.SourceCommand.Execute(null);

        Assert.That(((RadioButton)window.FindName("SourceTab")).IsChecked, Is.True);
    }

    [Test]
    public void AStagesName_KeepsTheWidthOfItsList_HoweverLongItsStateIs()
    {
        RecordsViewModel model = new RecordsViewModel(Named(BymPieces(_folder), "bym-mcp-identity"), "Plan", _ => { });
        RecordsWindow window = new RecordsWindow(model);
        FrameworkElement content = (FrameworkElement)window.Content;
        content.Measure(new Size(1000, 720));
        content.Arrange(new Rect(0, 0, 1000, 720));
        content.UpdateLayout();
        ListBox entries = (ListBox)window.FindName("Entries");
        TextBox research = Descendants<TextBox>(entries).First(box => box.Text == "Research");

        Assert.That(research.ActualWidth, Is.GreaterThan(entries.ActualWidth / 2), "the skipped Research row's long state does not squeeze its name");
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, index);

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
}
