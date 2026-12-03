using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Settings;
using Theseus.Tests.Projects;
using Theseus.Tests.ViewModels;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.Windows;

/// <summary>
/// Pictures of All projects with a filter on and a column collapsed, in the light, dark and high-contrast colours, for the
/// record of the change. Written only into the folder <c>THESEUS_KANBAN_THEME_SHOTS</c> names. High contrast is
/// Theseus's own contrast colours through the test seam: the machine's contrast theme is not switched.
/// </summary>
[TestFixture]
[Explicit("Writes pictures into the folder named by THESEUS_KANBAN_THEME_SHOTS")]
public class KanbanThemePictureTests
{
    [Test]
    public void AllProjects_WithAFilterOn_InEachTheme()
    {
        string? folder = Environment.GetEnvironmentVariable("THESEUS_KANBAN_THEME_SHOTS");

        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            Assert.Ignore("Set THESEUS_KANBAN_THEME_SHOTS to a folder.");
        }

        using TestProjectsFolder projects = TestProjectsFolder.Create();
        ProjectViews views = new ProjectViews(projects);
        Func<bool> original = ThemeApplier.IsHighContrast;

        MainWindowFixture.Run((window, shell) =>
        {
            try
            {
                foreach ((string? name, AppTheme theme, bool contrast) in new[] { ("light", AppTheme.Light, false), ("dark", AppTheme.Dark, false), ("high-contrast", AppTheme.Light, true) })
                {
                    ThemeApplier.IsHighContrast = () => contrast;
                    ThemeApplier.Apply(theme);

                    KanbanViewModel kanban = KanbanViewModel.Build(
                        [
                            new KanbanProjectSource(TheseusProject, "Theseus", views.Theseus(SessionLifecycle.Running)) { WaitingCount = 2 },
                            new KanbanProjectSource(BuildYourMarket, "BuildYourMarket MCP", views.BuildYourMarket()),
                        ],
                        views.Settings, _ => null, _ => { }, (_, _) => { });
                    kanban.ShowsAll = true;
                    kanban.KindFilters.Single(kind => kind.Kind == Model.Projects.PieceKind.Build).IsChecked = true;
                    kanban.Columns.Single(column => column.Name == "Plan").IsCollapsed = true;

                    shell.ShowAllProjects(kanban, [new ProjectTabViewModel(TheseusProject, "Theseus", false, null)]);
                    FrameworkElement content = (FrameworkElement)window.Content;
                    content.Measure(new Size(1600, 820));
                    content.Arrange(new Rect(0, 0, 1600, 820));
                    content.UpdateLayout();

                    RenderTargetBitmap bitmap = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(content);
                    PngBitmapEncoder png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));

                    using FileStream file = File.Create(Path.Combine(folder, $"kanban-filter-{name}.png"));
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
