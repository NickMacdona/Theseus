using Theseus.App.ViewModels;
using Theseus.Model.CiStatus;
using Theseus.Model.Domain;
using Theseus.Model.Kanban;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The projects kanban's filter and its redraw in place
/// (projects-kanban spec AC 26), over the project view's own fixtures.
/// </summary>
[TestFixture]
public class KanbanFilterAndRedrawTests
{
    private TestProjectsFolder _folder = null!;
    private ProjectViews _views = null!;
    private ProjectViewModel? _theseus;
    private ProjectViewModel? _buildYourMarket;

    [SetUp]
    public void SetUp()
    {
        _folder = TestProjectsFolder.Create();
        _views = new ProjectViews(_folder);
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    private KanbanViewModel Kanban(Func<string, KanbanCardLinks?>? linksOf = null) =>
        KanbanViewModel.Build(
            [
                new KanbanProjectSource(ProjectViewFixtures.TheseusProject, "Theseus",
                    _theseus = _views.Theseus(SessionLifecycle.Running, previous: _theseus)),
                new KanbanProjectSource(ProjectViewFixtures.BuildYourMarket, "BuildYourMarket MCP",
                    _buildYourMarket = _views.BuildYourMarket(previous: _buildYourMarket)),
            ],
            _views.Settings, linksOf ?? (_ => null), _ => { }, (_, _) => { });

    [Test]
    public void ThereIsAToggle_ForEveryKindOfCard()
    {
        Assert.That(Kanban().KindFilters.Select(kind => kind.Kind), Is.EqualTo(Enum.GetValues<PieceKind>()));
    }

    [Test]
    public void ChoosingAKind_ShowsOnlyItsCards_AndShowAllShowsEveryCardAgain()
    {
        KanbanViewModel kanban = Kanban();
        PieceKind kind = kanban.Cards.First().Kind;
        Assume.That(kanban.Cards.Select(card => card.Kind).Distinct().Count(), Is.GreaterThan(1), "cards of several kinds");

        kanban.KindFilters.Single(each => each.Kind == kind).IsChecked = true;

        Assert.That(kanban.Cards.Where(card => card.IsShown).Select(card => card.Kind).Distinct(), Is.EqualTo(new[] { kind }));
        Assert.That(kanban.ShowsAll, Is.False);

        kanban.ShowsAll = true;

        Assert.That(kanban.Cards.All(card => card.IsShown), Is.True);
        Assert.That(kanban.KindFilters.Any(each => each.IsChecked), Is.False);
    }

    [Test]
    public void RunningOnly_ShowsOnlyCardsASessionIsWorkingOn()
    {
        KanbanViewModel kanban = Kanban();
        Assume.That(kanban.Cards.Count(card => card.IsRunning), Is.InRange(1, kanban.Cards.Count() - 1), "running cards and others");

        kanban.RunningOnly = true;

        Assert.That(kanban.Cards.Where(card => card.IsShown), Is.EqualTo(kanban.Cards.Where(card => card.State == StageNodeState.Busy)));
    }

    [Test]
    public void EachToggle_CountsItsCards_AndAKindWithNoneIsDisabledButStays()
    {
        KanbanViewModel kanban = Kanban();

        Assert.Multiple(() =>
        {
            foreach (KanbanKindFilterViewModel each in kanban.KindFilters)
            {
                int count = kanban.Cards.Count(card => card.Kind == each.Kind);
                Assert.That(each.Label, Does.EndWith($"({count})"), each.Kind.ToString());
                Assert.That(each.IsEnabled, Is.EqualTo(count > 0), each.Kind.ToString());
            }

            Assert.That(kanban.ShowAllLabel, Is.EqualTo($"Show all ({kanban.Cards.Count()})"));
            Assert.That(kanban.RunningOnlyLabel, Does.EndWith($"({kanban.Cards.Count(card => card.IsRunning)})"));
        });
    }

    [Test]
    public void ARowOrColumnTheFilterEmpties_KeepsItsHeader_AndSaysNoneMatch()
    {
        KanbanViewModel kanban = Kanban();
        PieceKind missing = Enum.GetValues<PieceKind>().FirstOrDefault(kind => kanban.KindFilters.Single(each => each.Kind == kind).Count == 0);
        Assume.That(kanban.KindFilters.Single(each => each.Kind == missing).Count, Is.Zero, "a kind the fixtures have no card of");

        kanban.Filter = kanban.Filter.WithKind(missing, true);

        Assert.Multiple(() =>
        {
            Assert.That(kanban.Rows.Select(row => row.FilterText), Is.All.EqualTo("none match the filter"));
            Assert.That(kanban.Columns.Where(column => column.Count > 0).Select(column => column.CountText), Is.All.EqualTo("none match the filter"));
            Assert.That(kanban.KindFilters.Single(each => each.Kind == missing).IsEnabled, Is.True, "a kind turned on can be turned off");
        });
    }

    [Test]
    public void TheFilter_IsRememberedNextRun()
    {
        KanbanViewModel kanban = Kanban();
        kanban.Filter = KanbanFilter.All.WithRunningOnly(true).WithKind(PieceKind.Bug, true);

        KanbanViewModel next = Kanban();

        Assert.That((next.RunningOnly, next.KindFilters.Single(each => each.Kind == PieceKind.Bug).IsChecked), Is.EqualTo((true, true)));
    }

    [Test]
    public void ARedraw_KeepsEveryCard_AndRedrawsOnlyTheOnesWhoseLinksChanged()
    {
        KanbanViewModel shown = Kanban();
        List<KanbanCardViewModel> before = shown.Cards.ToList();
        KanbanCardViewModel changed = before.First(card => card.Box.Piece.CardKey is { Length: > 0 });
        changed.IsRealised = true;
        KanbanCardLinks links = KanbanCardLinks.None with { CiText = "PR 41 · ✓ CI passed", CiState = CiState.Passed };
        HashSet<KanbanCardViewModel> redrawn = [];

        foreach (KanbanCardViewModel card in before)
        {
            card.PropertyChanged += (_, _) => redrawn.Add(card);
        }

        bool updated = shown.TryUpdate(Kanban(key => key == changed.Box.Piece.CardKey ? links : null));

        Assert.Multiple(() =>
        {
            Assert.That(updated, Is.True);
            Assert.That(shown.Cards, Is.EqualTo(before).Using<KanbanCardViewModel>(ReferenceEquals));
            Assert.That(redrawn, Is.EquivalentTo(before.Where(card => card.Box.Piece.CardKey == changed.Box.Piece.CardKey)));
            Assert.That(changed.Links, Is.SameAs(links));
            Assert.That(changed.IsRealised, Is.True, "a card drawn in full stays so");
        });
    }

    [Test]
    public void ARedrawOfOtherProjects_IsNotTakenInPlace()
    {
        KanbanViewModel shown = Kanban();
        KanbanViewModel other = KanbanViewModel.Build([new KanbanProjectSource(ProjectViewFixtures.TheseusProject, "Theseus", _views.Theseus())],
            _views.Settings, _ => null, _ => { }, (_, _) => { });

        Assert.That(shown.TryUpdate(other), Is.False);
        Assert.That(shown.Rows, Has.Count.EqualTo(2));
    }

    [Test]
    public void ARedraw_KeepsTheFilter()
    {
        KanbanViewModel shown = Kanban();
        shown.RunningOnly = true;

        shown.TryUpdate(Kanban());

        Assert.That(shown.Cards.Where(card => card.IsShown).All(card => card.IsRunning), Is.True);
    }
}
