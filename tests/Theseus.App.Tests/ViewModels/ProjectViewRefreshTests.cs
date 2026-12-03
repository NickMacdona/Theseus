using System.ComponentModel;
using Theseus.App.ViewModels;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// A refresh updates the project view in place: boxes are matched by piece name, headings and rounds by their number,
/// new ones added and gone ones dropped, and what the owner has selected, folded and filtered stays.
/// </summary>
[TestFixture]
public class ProjectViewRefreshTests
{
    private static readonly string[] Lists =
    [
        nameof(ProjectViewModel.Roots), nameof(ProjectViewModel.FlowRoots), nameof(ProjectViewModel.Phases), nameof(ProjectViewModel.ShownPhases),
        nameof(ProjectViewModel.Rounds), nameof(ProjectViewModel.ShownRounds), nameof(ProjectViewModel.Waits), nameof(ProjectViewModel.ShownWaits),
        nameof(ProjectViewModel.Counts), nameof(ProjectViewModel.Tabs),
    ];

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
    public void TheSameProjectRefreshed_IsTheSameView_WithEveryBoxAndHeadingKept()
    {
        ProjectViewModel view = _views.Theseus();
        List<PieceNodeViewModel> boxes = [.. view.AllNodes];
        List<ObjectiveHeadingViewModel> objectives = [.. view.AllObjectives];
        IReadOnlyList<PhaseHeadingViewModel> phases = view.Phases;

        ProjectViewModel again = _views.Theseus(previous: view);

        Assert.Multiple(() =>
        {
            Assert.That(again, Is.SameAs(view));
            Assert.That(again.AllNodes, Is.EqualTo(boxes).Using<PieceNodeViewModel>(ReferenceEquals));
            Assert.That(again.AllObjectives, Is.EqualTo(objectives).Using<ObjectiveHeadingViewModel>(ReferenceEquals));
            Assert.That(again.Phases, Is.SameAs(phases));
        });
    }

    [Test]
    public void ARefreshThatChangesNothing_ReplacesNoListOnScreen()
    {
        ProjectViewModel view = _views.Theseus();
        List<string> raised = [];
        view.PropertyChanged += (_, args) => raised.Add(args.PropertyName ?? string.Empty);

        _views.Theseus(previous: view);

        Assert.That(raised, Has.None.AnyOf(Lists));
    }

    [Test]
    public void ARecordRewritten_OrAFreshRead_RedrawsNoBox()
    {
        ProjectViewModel view = _views.Theseus();
        List<int> versions = [.. view.AllNodes.Select(box => box.Version)];

        _folder.Write($"{TheseusProject}/work/stop-timing/plan.md", "# A plan, rewritten in other words\n");
        _folder.Write($"{TheseusProject}/work/project-view/review.md", "# A review, rewritten\n");
        _views.Of(Read(_folder, TheseusProject), [Card(Git22, SessionLifecycle.Idle)], previous: view);
        _views.Of(Read(_folder, TheseusProject), [Card(Git22, SessionLifecycle.Idle)], previous: view);

        Assert.That(view.AllNodes.Select(box => box.Version), Is.EqualTo(versions));
    }

    [Test]
    public void ALiveSessionChangingState_RedrawsItsBox_InPlace()
    {
        ProjectViewModel view = _views.Theseus(SessionLifecycle.Idle);
        PieceNodeViewModel box = view.AllNodes.Single(node => node.Piece.IsCurrentPiece && node.Piece.CardKey == Git22);
        string idle = box.SessionMark;
        bool redrawn = false;
        box.PropertyChanged += (_, _) => redrawn = true;

        _views.Theseus(SessionLifecycle.Running, previous: view);

        Assert.Multiple(() =>
        {
            Assert.That(view.AllNodes, Does.Contain(box));
            Assert.That(box.SessionMark, Is.Not.EqualTo(idle));
            Assert.That(redrawn, Is.True);
        });
    }

    [Test]
    public void AStageGoingStuck_RedrawsTheSameBoxes()
    {
        ProjectViewModel view = _views.BuildYourMarket();
        List<PieceNodeViewModel> boxes = [.. view.AllNodes];
        List<string> before = [.. boxes.Select(box => box.StatusText)];

        _folder.Write($"{ProjectViewFixtures.BuildYourMarket}/work/bym-mcp-host/evidence.md", FailedEvidence);
        _views.Of(Read(_folder, ProjectViewFixtures.BuildYourMarket), BuildYourMarketBoard(), BuildYourMarketLinks(), previous: view);

        Assert.That(view.AllNodes, Is.EqualTo(boxes).Using<PieceNodeViewModel>(ReferenceEquals));
        Assert.That(boxes.Select(box => box.StatusText), Is.Not.EqualTo(before));
    }

    [Test]
    public void ATickedCriterion_ShowsOnTheSameObjectiveHeading()
    {
        ProjectViewModel view = _views.Theseus();
        ObjectiveHeadingViewModel heading = view.AllObjectives.First(each => each.Criteria.Any(criterion => criterion.Text == "A criterion."));
        string before = heading.CriteriaText;
        string path = Path.Combine(_folder.Home(TheseusProject), "project.md");
        File.WriteAllText(path, File.ReadAllText(path).Replace("- [ ] A criterion.", "- [x] A criterion.", StringComparison.Ordinal));

        _views.Of(Read(_folder, TheseusProject), [Card(Git22, SessionLifecycle.Idle)], previous: view);

        Assert.That(view.AllObjectives, Does.Contain(heading));
        Assert.That(heading.CriteriaText, Is.Not.EqualTo(before));
    }

    [Test]
    public void ARowWritten_MovesTheUnlistedBox_UnderItsObjective_KeepingEveryBox()
    {
        ProjectFileReading reading = WriteBuildYourMarket(_folder);
        ProjectViewModel view = _views.Of(Read(_folder, ProjectViewFixtures.BuildYourMarket), BuildYourMarketBoard(), BuildYourMarketLinks());
        PieceNodeViewModel unlisted = view.Unlisted.Single().Pieces.Single(box => box.Piece.CardKey == RedirectAnchoring);
        List<PieceNodeViewModel> others = [.. view.AllNodes.Where(box => box.Piece.CardKey != RedirectAnchoring)];
        ProjectRowAddition addition = AddToProjectFlow.Ask([reading], RedirectAnchoring, "Redirect anchoring", "Theseus",
            ProjectViewFixtures.BuildYourMarket, (options, name, _) => new AddToProjectChoice(options.Single().Name, "1.1", name), out _)!;
        string file = Path.Combine(reading.Folder!, ProjectFile.FileName);
        File.WriteAllText(file, ProjectFileEditor.AddRow(File.ReadAllText(file), addition.Objective, addition.Row));

        _views.Of(Read(_folder, ProjectViewFixtures.BuildYourMarket), BuildYourMarketBoard(), BuildYourMarketLinks(), previous: view);

        Assert.Multiple(() =>
        {
            Assert.That(view.Unlisted.SelectMany(group => group.Pieces), Does.Not.Contain(unlisted));
            Assert.That(view.AllObjectives.Single(heading => heading.Number == "1.1").Pieces, Does.Contain(unlisted));
            Assert.That(unlisted.Piece.IsListed, Is.True);
            Assert.That(others.Where(box => view.AllNodes.Any(node => node.Name == box.Name)),
                Is.All.Matches<PieceNodeViewModel>(box => view.AllNodes.Contains(box)));
        });
    }

    [Test]
    public void TheSelectionAndAFold_SurviveARefresh()
    {
        ProjectViewModel view = _views.Theseus();
        PieceNodeViewModel box = view.AllNodes.First();
        ObjectiveHeadingViewModel heading = view.AllObjectives.First();
        view.Select(box);
        heading.ToggleCommand.Execute(null);
        bool open = heading.IsOpen;

        _views.Theseus(SessionLifecycle.Running, previous: view);

        Assert.Multiple(() =>
        {
            Assert.That(view.Selection, Is.SameAs(box));
            Assert.That(box.IsSelected, Is.True);
            Assert.That(heading.IsOpen, Is.EqualTo(open));
        });
    }

    [Test]
    public void TheFilter_SurvivesARefresh()
    {
        ProjectViewModel view = _views.Theseus();
        StageNodeState state = view.AllNodes.First().State;
        view.ToggleFilter(state, add: false);

        _views.Theseus(SessionLifecycle.Running, previous: view);

        Assert.That(view.Filter, Does.Contain(state));
    }

    [Test]
    public void TheGroupingChosen_SurvivesARefresh()
    {
        ProjectViewModel view = _views.Theseus();
        view.IsGroupedByFlow = true;

        _views.Theseus(previous: view);

        Assert.That(view.IsGroupedByFlow, Is.True);
    }

    [Test]
    public void AWaitLineKept_ActsOnTheNewReading()
    {
        ProjectViewModel view = _views.OneAlsoInAlpha();
        WaitItemViewModel line = view.Waits.Single(each => each.Item.Kind == WaitKind.KeepInOneProject);

        _views.OneAlsoInAlpha(_views.Actions with { KeepInProject = (key, project) => _views.Ran.Add($"Again:{key}:{project}") }, view);
        line.Answers[1].Command.Execute(null);

        Assert.That(view.Waits, Does.Contain(line));
        Assert.That(_views.Ran, Is.EqualTo(new[] { $"Again:{ACard}:{OneProject}" }));
    }

    [Test]
    public void ALeadGone_TakesTheLeadLineOff_AsANewViewWouldShowIt()
    {
        ProjectViewModel view = _views.Large();
        ProjectViewModel fresh = _views.Large(lead: null, write: false);

        _views.Large(lead: null, previous: view, write: false);

        Assert.That((view.LeadText, view.FocusLeadToolTip), Is.EqualTo((fresh.LeadText, fresh.FocusLeadToolTip)));
    }
}
