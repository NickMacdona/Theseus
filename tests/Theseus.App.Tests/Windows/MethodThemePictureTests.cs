using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Theseus.App.Markdown;
using Theseus.App.Method;
using Theseus.App.Services;
using Theseus.Infrastructure.Platform.Edge;
using Theseus.Model.Settings;
using Theseus.ViewModels.Method;

namespace Theseus.Tests.Windows;

/// <summary>
/// Pictures of the Method window over this repository's method, its diagrams drawn by this machine's Edge, in the light,
/// dark and high-contrast colours: the overview, the feature pipeline, the first rules and what Theseus enforces.
/// Written only into the folder <c>THESEUS_METHOD_SHOTS</c> names.
/// </summary>
[TestFixture]
[Explicit("Runs Edge, and writes pictures into the folder named by THESEUS_METHOD_SHOTS")]
public class MethodThemePictureTests
{
    private static readonly string[] Shown = ["overview", "pipeline/feature", "rules/1", "enforced"];

    [Test]
    public void TheMethodWindow_InEachTheme()
    {
        string? folder = Environment.GetEnvironmentVariable("THESEUS_METHOD_SHOTS");

        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            Assert.Ignore("Set THESEUS_METHOD_SHOTS to a folder.");
        }

        string edge = new EdgeExecutable().Find() ?? throw new InconclusiveException("Microsoft Edge is not installed here.");
        string work = Directory.CreateTempSubdirectory("theseus-method-shots").FullName;
        Func<bool> original = ThemeApplier.IsHighContrast;

        MainWindowFixture.Run((_, _) =>
        {
            Application.Current.Resources[DiagramPictures.ResourceKey] = new DiagramPictures(
                new EdgeDiagramDrawing(Path.Combine(work, "page"), () => edge, TimeSpan.FromMinutes(2)), Dispatcher.CurrentDispatcher);

            try
            {
                foreach ((string name, AppTheme theme, bool contrast) in new[] { ("light", AppTheme.Light, false), ("dark", AppTheme.Dark, false), ("high-contrast", AppTheme.Light, true) })
                {
                    ThemeApplier.IsHighContrast = () => contrast;
                    ThemeApplier.Apply(theme);
                    MethodViewModel model = new MethodWindowModel().Model;
                    MethodWindow window = new(model) { Width = 1400, Height = 1000, Left = -30000, Top = 0, ShowActivated = false, ShowInTaskbar = false };
                    window.Show();

                    foreach (string id in Shown)
                    {
                        model.Selected = model.Parts.Single(part => part.Id == id);
                        WaitForDiagrams(window);
                        Save(window, Path.Combine(folder, $"method-{id.Replace('/', '-')}-{name}.png"));
                    }

                    window.Close();
                }
            }
            finally
            {
                ThemeApplier.IsHighContrast = original;
                ThemeApplier.Apply(AppTheme.Light);
                Application.Current.Resources.Remove(DiagramPictures.ResourceKey);
            }
        });
    }

    private static void WaitForDiagrams(MethodWindow window)
    {
        DateTime until = DateTime.UtcNow.AddMinutes(3);
        Pump();

        while (DateTime.UtcNow < until && DiagramsIn(window).Any(diagram => !diagram.IsResolved))
        {
            Pump();
            Thread.Sleep(20);
        }

        Pump();
    }

    private static IEnumerable<DiagramView> DiagramsIn(MethodWindow window) =>
        window.PageView.Document?.Blocks.OfType<BlockUIContainer>().Select(container => container.Child).OfType<DiagramView>() ?? [];

    private static void Save(MethodWindow window, string path)
    {
        FrameworkElement content = (FrameworkElement)window.Content;
        Size size = new(1384, 960);
        content.Measure(size);
        content.Arrange(new Rect(size));
        content.UpdateLayout();
        DrawingVisual background = new();

        using (DrawingContext drawing = background.RenderOpen())
        {
            drawing.DrawRectangle(window.TryFindResource("SolidBackgroundFillColorBaseBrush") as Brush ?? Brushes.White, null, new Rect(size));
        }

        RenderTargetBitmap bitmap = new((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(background);
        bitmap.Render(content);
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(bitmap));

        using FileStream file = File.Create(path);
        png.Save(file);
    }

    private static void Pump()
    {
        DispatcherFrame frame = new();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
