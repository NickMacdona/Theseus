using Theseus.App.ViewModels;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The project view's commands are all always there: one the host cannot run shows disabled with why, never left out.
/// </summary>
[TestFixture]
public class ProjectCommandsTests
{
    private TestProjectsFolder _folder = null!;
    private ProjectViews _views = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = TestProjectsFolder.Create();
        _views = new ProjectViews(_folder);
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void AWaitsAnswer_TheHostCannotRun_ShowsDisabled_SayingWhy()
    {
        ProjectViewModel view = _views.OneAlsoInAlpha(_views.Actions with { KeepInProject = null });
        WaitItemViewModel wait = view.Waits.Single(each => each.Item.Kind == WaitKind.KeepInOneProject);

        Assert.That(wait.Answers, Has.Count.EqualTo(2));
        Assert.That(wait.Answers.Select(answer => answer.Command.CanExecute(null)), Has.All.False);
        Assert.That(wait.Answers.Select(answer => answer.Then), Has.All.EqualTo(ProjectCommands.NotHere));
    }

    [Test]
    public void AnUnlistedBox_WhoseHostCannotAddToAProject_ShowsAddToProjectDisabled_SayingWhy()
    {
        ProjectViewModel view = _views.BuildYourMarket(actions: _views.Actions with { AddToProject = null });
        PieceActionViewModel add = view.Unlisted.Single().Pieces.First().Actions.Single(action => action.Label == ProjectViewModel.AddToProjectLabel);

        Assert.That(add.IsEnabled, Is.False);
        Assert.That(add.ToolTip, Is.EqualTo(ProjectCommands.NotHere));
    }

    [Test]
    public void TheViewsOwnCommands_GivenNone_AreStillThere_Disabled()
    {
        ProjectViewModel view = _views.One("feature", actions: _views.Actions with { CloseProject = null, ArchiveProject = null });

        Assert.That(view.CloseProjectCommand.CanExecute(null), Is.False);
        Assert.That(view.ArchiveProjectCommand.CanExecute(null), Is.False);
        Assert.That(((UnavailableCommand)view.CloseProjectCommand).Reason, Is.EqualTo(ProjectCommands.NotHere));
    }

    [Test]
    public void ACommandTheHostGives_Runs()
    {
        ProjectViewModel view = _views.One("feature", actions: _views.Actions with { CloseProject = project => _views.Ran.Add($"Close:{project}") });

        view.CloseProjectCommand.Execute(null);

        Assert.That(_views.Ran, Is.EqualTo(new[] { $"Close:{ProjectViewFixtures.OneProject}" }));
    }
}
