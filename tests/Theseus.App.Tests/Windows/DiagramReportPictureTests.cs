using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Theseus.App;
using Theseus.App.Markdown;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Infrastructure.Platform.Edge;
using Theseus.Model.Markdown;
using Theseus.Model.Settings;

namespace Theseus.Tests.Windows;

/// <summary>
/// Pictures of the Report window showing a report with three diagrams, one of them broken on purpose, drawn by this
/// machine's Edge, in the light, dark and high-contrast colours. Written only into the folder
/// <c>THESEUS_DIAGRAM_SHOTS</c> names. High contrast is Theseus's own contrast colours through the test seam.
/// </summary>
[TestFixture]
[Explicit("Runs Edge, and writes pictures into the folder named by THESEUS_DIAGRAM_SHOTS")]
public class DiagramReportPictureTests
{
    private const string Report = "# How a report reaches the user\n\nDelivers: none\n\n"
        + "The main flow: a session writes its report, Theseus checks its diagrams, and the user reads it.\n\n"
        + "```mermaid\nflowchart LR\n  W[Session writes] --> C{Diagrams draw?}\n  C -- yes --> R[Report window]\n  C -- no --> S[Session told what to fix]\n  S --> W\n```\n\n"
        + "The key interaction, between a session and Theseus:\n\n"
        + "```mermaid\nsequenceDiagram\n  participant S as Session\n  participant T as Theseus\n  participant U as The user\n  S->>T: report_back\n  T-->>S: Reported, diagrams checked\n  T->>U: Report to read\n  U->>T: Accept\n```\n\n"
        + "A diagram broken on purpose, to show what the user sees:\n\n"
        + "```mermaid\nflowchart TB\n  A[Written] --> B[Checked]\n  B -->\n```\n\nThe end.\n";

    [Test]
    public void AReportWithThreeDiagrams_OneBroken_InEachTheme()
    {
        string? folder = Environment.GetEnvironmentVariable("THESEUS_DIAGRAM_SHOTS");

        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            Assert.Ignore("Set THESEUS_DIAGRAM_SHOTS to a folder.");
        }

        string edge = new EdgeExecutable().Find() ?? throw new InconclusiveException("Microsoft Edge is not installed here.");
        string work = Directory.CreateTempSubdirectory("theseus-diagram-shots").FullName;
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
                    Save(Shown(), Path.Combine(folder, $"report-diagrams-{name}.png"));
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

    private static ReportWindow Shown()
    {
        ReportWindowViewModel model = new(new ReportToRead("lk-1", "Diagrams are drawn", @"<root>\work\diagrams\REPORT.md", null, []),
            _ => null, (_, _) => new SendBackOutcome(null, string.Empty), _ => { });
        Task loading = model.LoadAsync(_ => Report);

        while (!loading.IsCompleted)
        {
            Pump();
        }

        ReportWindow window = new(model) { Width = 900, Height = 1500, Left = -30000, Top = 0, ShowActivated = false, ShowInTaskbar = false };
        window.Show();

        System.Diagnostics.Stopwatch drawing = System.Diagnostics.Stopwatch.StartNew();
        DateTime until = DateTime.UtcNow.AddMinutes(5);

        while (DateTime.UtcNow < until && (model.DiagramsWaiting > 0 || !DiagramsIn(window).Any()))
        {
            Pump();
            Thread.Sleep(20);
        }

        Pump();
        TestContext.Progress.WriteLine($"Diagrams resolved in {drawing.ElapsedMilliseconds} ms; waiting: {model.DiagramsWaiting}");

        return window;
    }

    private static IEnumerable<DiagramView> DiagramsIn(ReportWindow window) =>
        window.ReportView.Document?.Blocks.OfType<BlockUIContainer>().Select(container => container.Child).OfType<DiagramView>() ?? [];

    private static void Save(ReportWindow window, string path)
    {
        FrameworkElement content = (FrameworkElement)window.Content;
        content.UpdateLayout();
        Size size = new(884, 1460);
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

        using (FileStream file = File.Create(path))
        {
            png.Save(file);
        }

        window.Close();
    }

    private static void Pump()
    {
        DispatcherFrame frame = new();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
