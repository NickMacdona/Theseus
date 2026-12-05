using Theseus.App.ViewModels;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ProjectViewFixtures;
using Theseus.ViewModels.Primitives;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// A button that cannot act is disabled with its own reason as its tooltip, never enabled to do nothing; a refusal found only at the press is answered in a dialog.
/// </summary>
[TestFixture]
public class ButtonReasonTests
{
    private const string Reason = "Its project is stopped";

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

    private PieceNodeViewModel BoxWith(ProjectCommands actions) =>
        _views.Theseus(actions: actions).AllNodes.First(node => node.Actions.Any(action => action.ToolTip == Reason));

    [Test]
    public void AButtonThatCannotRun_IsDisabled_WithItsReasonAsItsToolTip()
    {
        PieceActionViewModel refused = BoxWith(_views.Actions with { WhyNot = (_, _) => Reason }).Actions.First(action => action.ToolTip == Reason);

        Assert.That((refused.IsEnabled, refused.Command.CanExecute(null)), Is.EqualTo((false, false)));
    }

    [Test]
    public void AButtonThatCanRun_HasNoNote()
    {
        IEnumerable<PieceActionViewModel> actions = _views.Theseus(actions: _views.Actions with { WhyNot = (_, _) => null })
            .AllNodes.SelectMany(node => node.Actions).Where(action => action.IsEnabled);

        Assert.That(actions.Select(action => action.Note), Is.Not.Empty.And.All.Null);
    }

    [Test]
    public void AStartRefusedAtThePress_IsExplainedInADialog_NotOnlyTheStatusBar()
    {
        List<string> notices = new List<string>();
        List<string> explained = new List<string>();
        WorkstreamCardViewModel card = new WorkstreamCardViewModel(ProjectCards.Card(Git22));
        ProjectCommands actions = ProjectViewCommands.For(key => key == Git22 ? card : null,
            new Command(_ => { }), new Command(_ => { }, _ => false), new Command(_ => { }),
            _ => { }, _ => { }, _ => { }, notices.Add, null, (_, _) => Reason,
            (title, text) => explained.Add($"{title}: {text}"));

        actions.Start(Git22);

        Assert.That(explained, Is.EqualTo(new[] { $"Can't start {card.Title} yet: {Reason}." }));
        Assert.That(notices, Is.Empty);
    }

    [Test]
    public void TheShellsReasons_AreAskedByCard_AndACardNotOnTheBoard_SaysSo()
    {
        WorkstreamCardViewModel card = new WorkstreamCardViewModel(ProjectCards.Card(Git22));
        ProjectCommands actions = ProjectViewCommands.For(key => key == Git22 ? card : null,
            new Command(_ => { }), new Command(_ => { }), new Command(_ => { }),
            _ => { }, _ => { }, _ => { }, _ => { }, null,
            (asked, action) => $"{asked.Key}:{action}");

        Assert.That(actions.WhyNot!(Git22, StageAction.Start), Is.EqualTo("git-22:Start"));
        Assert.That(actions.WhyNot!("gone", StageAction.Start), Is.EqualTo("gone is not on the board"));
    }
}
