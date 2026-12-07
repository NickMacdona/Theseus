using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Theseus.App;
using Theseus.App.ViewModels;

namespace Theseus.Tests.Windows;

/// <summary>
/// The toolbar's view buttons and the commands that act on what is shown. The board offers All projects, All projects
/// offers Board, and a project offers both; Board and All projects are also in View, with Ctrl+B and Ctrl+0. The board
/// shows the card commands, and a project shows the project's own.
/// </summary>
[TestFixture]
[NonParallelizable]
public class ProjectViewCommandTests
{
    [Test]
    public void OnTheBoard_TheToolbarOffersAllProjects_NotBoard() =>
        MainWindowFixture.Run((window, shell) =>
        {
            Assert.That(Shown(window), Does.Contain("All projects").And.No.Contain("Board"));

            ((Button)window.FindName("AllProjectsButton")).Command.Execute(null);

            Assert.That(shell.OpenAllProjectsCommand.Runs, Has.Count.EqualTo(1));
        });

    [Test]
    public void OnAllProjects_TheToolbarOffersBoard_NotAllProjects() =>
        MainWindowFixture.Run((window, shell) =>
        {
            shell.ShowAllProjects(KanbanViewModel.Build([], new Theseus.Tests.ViewModels.MemorySettingsStore(), _ => null, _ => { }, (_, _) => { }), []);
            window.UpdateLayout();

            Assert.That(Shown(window), Does.Contain("Board").And.No.Contain("All projects"));

            ((Button)window.FindName("BoardButton")).Command.Execute(null);

            Assert.That(shell.CloseProjectCommand.Runs, Has.Count.EqualTo(1));
        });

    [Test]
    public void InAProject_TheToolbarOffersBoardAndAllProjects() =>
        MainWindowFixture.Run((window, shell) =>
        {
            shell.ShowProjectView();
            window.UpdateLayout();

            Assert.That(Shown(window), Is.SupersetOf(new[] { "Board", "All projects" }));
        });

    [Test]
    public void ViewsBoardAndAllProjectsItems_RunTheSameCommands_WithCtrlBAndCtrl0() =>
        MainWindowFixture.Run((window, shell) =>
        {
            MenuItem board = (MenuItem)window.FindName("BoardMenu");
            MenuItem all = (MenuItem)window.FindName("AllProjectsMenu");

            board.Command.Execute(null);
            all.Command.Execute(null);

            Assert.That((board.InputGestureText, all.InputGestureText), Is.EqualTo(("Ctrl+B", "Ctrl+0")));
            Assert.That((shell.CloseProjectCommand.Runs.Count, shell.OpenAllProjectsCommand.Runs.Count), Is.EqualTo((1, 1)));
        });

    [Test]
    public void OnTheBoard_TheCardCommandsShow_AndTheProjectsDoNot() =>
        MainWindowFixture.Run((window, _) =>
        {
            Assert.That(Shown(window), Is.SupersetOf(new[] { "Start selected", "Stop selected", "Archive selected", "Fold cards with no session" }));
            Assert.That(Shown(window), Has.None.EqualTo("Start the project").And.None.EqualTo("Stop the project").And.None.EqualTo("More project commands"));
        });

    [Test]
    public void InAProject_TheProjectsCommandsShow_AndTheCardCommandsDoNot() =>
        MainWindowFixture.Run((window, shell) =>
        {
            shell.ShowProjectView();
            window.UpdateLayout();

            Assert.That(Shown(window), Is.SupersetOf(new[] { "Start the project", "Stop the project", "More project commands", "Fold all", "Unfold all" }));
            Assert.That(Shown(window), Has.None.EqualTo("Start selected").And.None.EqualTo("Stop selected").And.None.EqualTo("Archive selected"));
        });

    [Test]
    public void TheProjectMenu_IsOnTheMenuBar_AfterWorkstream() =>
        MainWindowFixture.Run((window, _) =>
        {
            List<string> top = [.. ((Menu)LogicalTreeHelper.GetChildren(window).OfType<DockPanel>().First().Children.OfType<Menu>().First())
                .Items.OfType<MenuItem>().Select(item => (string)item.Header)];

            Assert.That(top.IndexOf("_Project"), Is.EqualTo(top.IndexOf("_Workstream") + 1));
        });

    private static List<string> Shown(Window window) =>
        [.. ((ToolBar)window.FindName("MainToolBar")).Items.OfType<ButtonBase>()
            .Where(button => button.Visibility == Visibility.Visible).Select(AutomationProperties.GetName)];
}
