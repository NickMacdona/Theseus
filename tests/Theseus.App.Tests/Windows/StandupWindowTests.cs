using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Theseus.App.ViewModels;

namespace Theseus.Tests.Windows;

/// <summary>
/// 1.10, criteria 10, 16 and 23: the standup window draws a row for every line of the shown tab, each with its source as
/// its tooltip, and the item's key as a link. With THESEUS_STANDUP_SCREENSHOTS set to a folder, it also keeps a picture of
/// the window, drawn from the invented report in <see cref="SecondaryWindows.Standup"/>.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class StandupWindowTests
{
    [Test]
    public void TheWindow_DrawsEveryRow_WithItsSourceAsTooltip_AndTheKeyAsALink()
    {
        using OpenedWindow opened = OpenedWindow.Of("Standup");
        StandupViewModel model = (StandupViewModel)opened.Window.DataContext;
        List<TextBlock> drawn = Descendants<TextBlock>(opened.Named<ScrollViewer>("ReportView"))
            .Where(block => block.IsVisible && block.ToolTip is string).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(drawn, Has.Count.EqualTo(model.Rows.Count));
            Assert.That(drawn.Select(block => (string)block.ToolTip), Is.EqualTo(model.Rows.Select(row => row.Source)));
            Assert.That(Descendants<TextBlock>(opened.Named<ScrollViewer>("ReportView"))
                .Where(block => block.IsVisible).SelectMany(block => block.Inlines.OfType<Hyperlink>()).Count(), Is.EqualTo(1),
                "the one item heading with a link");
        });

        Keep(opened.Window, "standup.png");
    }

    private static void Keep(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("THESEUS_STANDUP_SCREENSHOTS") is not { Length: > 0 } folder
            || window.Content is not FrameworkElement root)
        {
            return;
        }

        RenderTargetBitmap bitmap = new((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(bitmap));

        using FileStream file = File.Create(Path.Combine(folder, name));
        png.Save(file);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T below in Descendants<T>(child))
            {
                yield return below;
            }
        }
    }
}
