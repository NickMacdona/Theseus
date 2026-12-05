using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.App.Views;
using Theseus.Infrastructure.Persistence.Projects;
using Theseus.Model.Projects;
using Theseus.Model.Settings;
using Theseus.Tests.Projects;
using Theseus.Tests.ViewModels;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.Windows;

/// <summary>
/// Pictures of one phase of a project's objectives view, in the light, dark and high-contrast colours, for the record of a
/// change. The project is read where <c>THESEUS_OBJECTIVES_HOME</c> (the projects folder) and
/// <c>THESEUS_OBJECTIVES_PROJECT</c> name it, the phase shown open is <c>THESEUS_OBJECTIVES_PHASE</c>, and the pictures are
/// written only into the folder <c>THESEUS_OBJECTIVES_SHOTS</c> names, prefixed with <c>THESEUS_OBJECTIVES_TAG</c>.
/// </summary>
[TestFixture]
[Explicit("Writes pictures into the folder named by THESEUS_OBJECTIVES_SHOTS")]
public class ObjectivesThemePictureTests
{
    [Test]
    public void OnePhaseOfTheObjectivesView_InEachTheme()
    {
        string? folder = Environment.GetEnvironmentVariable("THESEUS_OBJECTIVES_SHOTS");
        string? home = Environment.GetEnvironmentVariable("THESEUS_OBJECTIVES_HOME");
        string? name = Environment.GetEnvironmentVariable("THESEUS_OBJECTIVES_PROJECT");
        int phase = int.TryParse(Environment.GetEnvironmentVariable("THESEUS_OBJECTIVES_PHASE"), out int number) ? number : 1;
        string tag = Environment.GetEnvironmentVariable("THESEUS_OBJECTIVES_TAG") ?? "objectives";

        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder) || string.IsNullOrWhiteSpace(home) || string.IsNullOrWhiteSpace(name))
        {
            Assert.Ignore("Set THESEUS_OBJECTIVES_SHOTS, THESEUS_OBJECTIVES_HOME and THESEUS_OBJECTIVES_PROJECT.");
        }

        using TestProjectsFolder projects = TestProjectsFolder.Create();
        ProjectViews views = new ProjectViews(projects);
        ProjectFileReading reading = new ProjectFileRepository().ReadAll(home).Single(each => each.Name == name);
        IReadOnlyList<PieceOfWork> pieces = PiecesOfWork.Build(reading, _ => null, [], []);
        Func<bool> original = ThemeApplier.IsHighContrast;

        MainWindowFixture.Run((_, _) =>
        {
            try
            {
                foreach ((string? theme, AppTheme colours, bool contrast) in new[] { ("light", AppTheme.Light, false), ("dark", AppTheme.Dark, false), ("high-contrast", AppTheme.Light, true) })
                {
                    ThemeApplier.IsHighContrast = () => contrast;
                    ThemeApplier.Apply(colours);

                    ProjectViewModel view = ProjectViewModel.Build(reading, pieces, LinksOn([], []), views.Tabs(name), views.Settings,
                        views.Actions, null, views.Edits, null);
                    view.IsGroupedByObjectives = true;

                    foreach (PhaseHeadingViewModel each in view.Phases)
                    {
                        each.IsOpen = each.Number == phase;
                    }

                    ProjectView control = new ProjectView { DataContext = view, Width = 1100, Height = 1700 };
                    FrameworkElement list = (FrameworkElement)control.FindName("ObjectiveList");
                    list.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
                    control.Measure(new Size(1100, 1700));
                    control.Arrange(new Rect(0, 0, 1100, 1700));
                    control.UpdateLayout();

                    RenderTargetBitmap bitmap = new RenderTargetBitmap((int)list.ActualWidth, (int)list.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(list);
                    PngBitmapEncoder png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));

                    using FileStream file = File.Create(Path.Combine(folder, $"{tag}-{theme}.png"));
                    png.Save(file);
                }
            }
            finally
            {
                ThemeApplier.IsHighContrast = original;
                ThemeApplier.Apply(AppTheme.Light);
            }
        });
    }
}
