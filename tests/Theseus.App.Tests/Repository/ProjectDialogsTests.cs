using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Theseus.App;
using Theseus.App.ViewModels;
using Theseus.Model.Colour;
using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;
using Theseus.Tests.Architecture;
using static Theseus.Tests.Projects.ProjectViewFixtures;
using Theseus.App.Controls;

namespace Theseus.Tests.Repository;

/// <summary>
/// A project's dialog, as WPF lays it out: Project properties, the title read only, the colour chosen from the project
/// palette, and the project.md path (1.1d AC 40). Start's confirmation is gone: a project's Start starts its run state
/// with no list to tick (1.1e AC 9).
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class ProjectDialogsTests
{
    private TestProjectsFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = TestProjectsFolder.Create();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    private static FrameworkElement LaidOut(Window window)
    {
        FrameworkElement content = (FrameworkElement)window.Content;

        content.Measure(new Size(520, 900));
        content.Arrange(new Rect(0, 0, 520, content.DesiredSize.Height));
        content.UpdateLayout();

        return content;
    }

    [Test]
    public void ProjectProperties_ShowsTheTitleToEdit_TheProjectPalette_AndTheProjectFileReadOnly()
    {
        ProjectPropertiesViewModel properties = new ProjectPropertiesViewModel(TheseusProject, "Theseus bootstrap", "#5E4BB0", @"C:\projects	heseus\project.md");
        ProjectPropertiesWindow window = new ProjectPropertiesWindow(properties);
        LaidOut(window);
        ListBox colours = (ListBox)window.FindName("ColourBox");

        Assert.That(((TextBox)window.FindName("TitleBox")).IsReadOnly, Is.False, "the title is edited here (1.1e AC 12a)");
        SettingRow file = (Theseus.App.Controls.SettingRow)window.FindName("FileRow");
        Assert.That(file.ToolTip as string, Does.Contain("Read only"));
        Assert.That((file.Value, file.Explanation), Is.EqualTo((@"C:\projects	heseus\project.md",
            "Read only: the file is where the project's folder is. Move the folder to move it.")), "shown, never edited here");
        Assert.That(colours.Items.Cast<ColourSwatchViewModel>().Select(swatch => swatch.Colour), Is.EqualTo(ProjectColourPalette.All));
        Assert.That(colours.SelectedValue, Is.EqualTo("#5E4BB0"));

        colours.SelectedValue = "#2F7D32";

        Assert.That(properties.ColourHex, Is.EqualTo("#2F7D32"));
    }

    [Test]
    public void AColourAnotherProjectHolds_IsMarked_AndNamesIt_ButCanStillBeChosen()
    {
        ProjectPropertiesViewModel properties = new ProjectPropertiesViewModel(TheseusProject, "Theseus bootstrap", "#5E4BB0", "project.md",
            new Dictionary<string, string> { ["BuildYourMarket MCP server"] = "#2F7D32" });
        ProjectPropertiesWindow window = new ProjectPropertiesWindow(properties);
        FrameworkElement laidOut = LaidOut(window);
        ColourSwatchViewModel taken = properties.Colours.Single(swatch => swatch.Colour == "#2F7D32");
        List<FrameworkElement> marks = Descendants<FrameworkElement>(laidOut).Where(mark => mark.Name == "TakenMark").ToList();

        Assert.That((taken.IsTaken, taken.ToolTip), Is.EqualTo((true, "#2F7D32, used by BuildYourMarket MCP server")));
        Assert.That(properties.Colours.Count(swatch => swatch.IsTaken), Is.EqualTo(1));
        Assert.That(marks.Count(mark => mark.Visibility == Visibility.Visible), Is.EqualTo(1));

        ((ListBox)window.FindName("ColourBox")).SelectedValue = "#2F7D32";

        Assert.That(properties.ColourHex, Is.EqualTo("#2F7D32"));
    }

    [Test]
    public void AColourFromOutsideThePalette_IsOfferedFirst_SoItIsNotLostByOpeningTheDialog()
    {
        ProjectPropertiesViewModel properties = new ProjectPropertiesViewModel("p", "P", "#123456", "project.md");

        Assert.That(properties.Colours[0].Colour, Is.EqualTo("#123456"));
        Assert.That(properties.Colours.Skip(1).Select(swatch => swatch.Colour), Is.EqualTo(ProjectColourPalette.All));
    }

    [Test]
    public void ProjectProperties_HasATabPerSection_AndOpensAtHoldouts_WhenSetTheHoldoutFolderAsks()
    {
        ProjectPropertiesViewModel properties = new ProjectPropertiesViewModel(TheseusProject, "Theseus", "#5E4BB0", "project.md")
        {
            OpenAt = ProjectPropertiesViewModel.HoldoutsTab,
            Leads = [new("git-22", "Theseus (git-22)")],
            Lead = "git-22",
            Holdout = new Theseus.Model.Links.HoldoutLocation(Path.GetTempPath(), false) { Source = Theseus.Model.Links.HoldoutSource.Recorded },
        };
        ProjectPropertiesWindow window = new ProjectPropertiesWindow(properties);
        TabControl tabs = (TabControl)window.FindName("Tabs");

        Assert.That(tabs.Items.Cast<TabItem>().Select(tab => tab.Header), Is.EqualTo(new[] { "General", "Lead and branches", "Holdouts" }));
        Assert.That(tabs.SelectedItem, Is.SameAs(window.FindName("HoldoutsTab")));

        SettingRow holdout = (Theseus.App.Controls.SettingRow)window.FindName("HoldoutRow");
        SettingRow lead = (Theseus.App.Controls.SettingRow)window.FindName("LeadRow");
        SettingRow rules = (Theseus.App.Controls.SettingRow)window.FindName("BranchRulesRow");
        LaidOut(window);

        Assert.That(holdout.Value, Is.EqualTo(Path.GetTempPath()), "a folder that is there");
        Assert.That(holdout.Explanation, Does.StartWith("Recorded in project.md, beside the repo."), "it says how it was found");
        Assert.That(holdout.Explanation, Does.Contain("Looked for in this order"));
        Assert.That(lead.Value, Is.EqualTo("Theseus (git-22)"), "the lead as text, changed through Change…");
        Assert.That(rules.Value, Is.EqualTo("Cannot be granted"), "no primary branch is named");
    }

    [Test]
    public void Options_HasATabPerSection_AndEverySettingSaysItsValueAndWhatItDoes()
    {
        string folder = Path.Combine(Path.GetTempPath(), "theseus-options-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        try
        {
            SettingsViewModel settings = new SettingsViewModel(new Theseus.Model.Settings.SettingsStore(Path.Combine(folder, "settings.json")), () => { })
            {
                Guards = [new GuardViewModel(new Theseus.Model.Guards.GuardInstallation(Theseus.Model.Guards.GuardCatalog.Holdout, Path.Combine(folder, "claude"), folder))],
                AutoMode = new AutoModeViewModel(new Theseus.Model.Settings.SettingsStore(Path.Combine(folder, "settings.json")),
                    new Theseus.Model.Guards.AutoModeEnvironment(Path.Combine(folder, "claude"))),
                LockTools = new LockOptionsViewModel(new Theseus.Model.Settings.SettingsStore(Path.Combine(folder, "settings.json")), () => []),
                FolderTrust = new FolderTrustViewModel(
                    new Theseus.Model.Trust.BaseFolderTrust(new Theseus.Model.Trust.ClaudeFolderTrust(Path.Combine(folder, ".claude.json"), Path.Combine(folder, "undo.json")),
                    new Theseus.Model.Settings.SettingsStore(Path.Combine(folder, "settings.json")), () => [])),
                Tags = null,
                Snapshots = new SnapshotsViewModel(new Theseus.Model.Persistence.DataSnapshots(folder), (_, _, _) => false, () => { }),
            };
            settings.OpenCommand.Execute(null);
            settings.HoldoutEntries = [new("theseus", folder, Theseus.Model.Links.HoldoutSource.Recorded)];
            SettingsWindow window = new SettingsWindow { DataContext = settings };
            TabControl tabs = (TabControl)window.FindName("Tabs");

            Assert.That(tabs.Items.Cast<TabItem>().Select(tab => tab.Header),
                Is.EqualTo(new[] { "General", "Board", "Folders", "Guards", "Tags", "Prompts", "Advanced" }));

            List<SettingRow> rows = new List<Theseus.App.Controls.SettingRow>();

            foreach (TabItem tab in tabs.Items)
            {
                tabs.SelectedItem = tab;
                FrameworkElement content = (FrameworkElement)window.Content;
                content.Measure(new Size(680, 2000));
                content.Arrange(new Rect(0, 0, 680, 2000));
                content.UpdateLayout();

                Assert.That(Descendants<Expander>(content), Is.Empty, $"{tab.Header}: tabs, not a column of expanders");
                Assert.That(Descendants<TextBox>(content), Is.Empty, $"{tab.Header}: no text box; a value is changed through a dialog");
                rows.AddRange(Descendants<Theseus.App.Controls.SettingRow>(content));
            }

            Assert.That(rows.Count, Is.GreaterThanOrEqualTo(17));
            Assert.That(rows.Where(row => string.IsNullOrWhiteSpace(row.Label) || string.IsNullOrWhiteSpace(row.Value) || string.IsNullOrWhiteSpace(row.Explanation))
                .Select(row => row.Label), Is.Empty, "every setting says its value and what it does now");
            Assert.That(rows.Single(row => row.Label == "theseus").Value, Is.EqualTo(folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public void NoOptionReachesEveryProject()
    {
        string options = File.ReadAllText(Path.Combine(new SourceTree().App, "SettingsWindow.xaml"));

        Assert.That(options, Does.Not.Contain("for every project"), "a project's holdout folder is its own (options-made-clear item 1)");
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T deeper in Descendants<T>(child))
            {
                yield return deeper;
            }
        }
    }
}
