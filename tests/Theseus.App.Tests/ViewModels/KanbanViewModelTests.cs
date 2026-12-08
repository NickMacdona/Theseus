using Theseus.App.ViewModels;
using Theseus.Model.Kanban;
using Theseus.Model.Projects;
using Theseus.Tests.Projects;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The projects kanban over the project view's own fixtures (projects-kanban spec AC 3 to 6, 8, 11, 14, 16, 19 to 21, 24):
/// a row per project, one card per box in the column of its stage, and its layout remembered.
/// </summary>
[TestFixture]
public class KanbanViewModelTests
{
    private TestProjectsFolder _folder = null!;
    private ProjectViews _views = null!;
    private List<string> _opened = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = TestProjectsFolder.Create();
        _views = new ProjectViews(_folder);
        _opened = [];
    }

    [TearDown]
    public void TearDown() => _folder.Dispose();

    private KanbanViewModel Kanban(params KanbanProjectSource[] sources) =>
        KanbanViewModel.Build(sources, _views.Settings, _ => null, name => _opened.Add($"project:{name}"),
            (project, piece) => _opened.Add($"piece:{project}/{piece}"));

    private KanbanProjectSource Theseus(int waiting = 0, string? putAway = null) =>
        new(ProjectViewFixtures.TheseusProject, "Theseus", _views.Theseus()) { WaitingCount = waiting, PutAway = putAway };

    private KanbanProjectSource BuildYourMarket() => new(ProjectViewFixtures.BuildYourMarket, "BuildYourMarket MCP", _views.BuildYourMarket());

    [Test]
    public void ThereIsARowPerProject_InTheOrderGiven()
    {
        KanbanViewModel kanban = Kanban(Theseus(), BuildYourMarket());

        Assert.That(kanban.Rows.Select(row => row.Title), Is.EqualTo(new[] { "Theseus", "BuildYourMarket MCP" }));
    }

    [Test]
    public void APutAwayProject_IsLeftOut_UntilClosedProjectsAreShown()
    {
        Assert.That(Kanban(Theseus(putAway: "closed"), BuildYourMarket()).Rows.Select(row => row.Title), Is.EqualTo(new[] { "BuildYourMarket MCP" }));

        Kanban().SetShowsClosed(true);
        KanbanViewModel shown = Kanban(Theseus(putAway: "closed"), BuildYourMarket());

        Assert.That(shown.Rows.Select(row => row.Title), Is.EqualTo(new[] { "BuildYourMarket MCP", "Theseus" }));
        Assert.That(shown.Rows[1].IsDimmed, Is.True);
        Assert.That(shown.Rows[1].PutAwayText, Is.EqualTo("closed"));
    }

    [Test]
    public void EveryBox_IsOneCard_InTheColumnOfItsStage()
    {
        KanbanProjectSource source = BuildYourMarket();
        KanbanViewModel kanban = Kanban(source);

        Assert.That(kanban.Cards.Select(card => card.Box), Is.EquivalentTo(source.View!.AllNodes));
        Assert.That(kanban.Cards.All(card => card.Column == KanbanPlacement.ColumnOf(card.Box.Piece)), Is.True);
        Assert.That(kanban.Rows[0].Cells.Select(cell => cell.Column.Column), Is.EqualTo(KanbanColumns.All));
    }

    [Test]
    public void APieceWaitingOnItsSpec_IsInSpec_AndItsButtonIsAcceptSpec()
    {
        KanbanCardViewModel card = Kanban(Theseus()).Cards.Single(each => each.Box.Name == "project-view");

        Assert.That(card.Column, Is.EqualTo(KanbanColumn.Spec));
        Assert.That(card.PrimaryAction?.Label, Does.StartWith("Accept spec"));
        Assert.That(card.MenuEntries.Count, Is.EqualTo(card.Box.Actions.Count));
    }

    [Test]
    public void ACardsButton_RunsTheProjectViewsAction()
    {
        KanbanCardViewModel card = Kanban(Theseus()).Cards.Single(each => each.Box.Name == "project-view");

        card.PrimaryAction!.Command.Execute(null);

        Assert.That(_views.Ran, Is.EqualTo(new[] { "AcceptSpec:project-view" }));
    }

    [Test]
    public void OpeningACard_OpensItsProjectWithThePiece_AndARowHeaderOpensTheProject()
    {
        KanbanViewModel kanban = Kanban(Theseus());

        kanban.Cards.Single(each => each.Box.Name == "project-view").OpenCommand.Execute(null);
        kanban.Rows[0].OpenCommand.Execute(null);

        Assert.That(_opened, Is.EqualTo(new[] { $"piece:{ProjectViewFixtures.TheseusProject}/project-view", $"project:{ProjectViewFixtures.TheseusProject}" }));
    }

    [Test]
    public void InACell_WaitingForYouComesFirst()
    {
        foreach (KanbanCellViewModel? cell in Kanban(Theseus(), BuildYourMarket()).Rows.SelectMany(row => row.Cells).Where(cell => cell.Cards.Count > 1))
        {
            List<int> waiting = cell.Cards.Select((card, index) => (card, index)).Where(entry => entry.card.State == StageNodeState.WaitingOnYou)
                .Select(entry => entry.index).ToList();

            Assert.That(waiting, Is.EqualTo(Enumerable.Range(0, waiting.Count)), cell.AutomationName);
        }
    }

    [Test]
    public void InACell_WaitingStuckBusyAndHoldoutsComeFirst_ThenTheRestInFileOrder()
    {
        StageNodeState[] states =
        [
            StageNodeState.Done, StageNodeState.Busy, StageNodeState.ToDo, StageNodeState.WaitingOnYou,
            StageNodeState.Checking, StageNodeState.Stuck, StageNodeState.NotNeeded,
        ];

        IReadOnlyList<(StageNodeState state, int index)> ordered = KanbanCellViewModel.Ordered(states.Select((state, index) => (state, index)), entry => entry.state);

        Assert.That(ordered.Select(entry => entry.index), Is.EqualTo(new[] { 3, 5, 1, 4, 0, 2, 6 }));
    }

    [Test]
    public void TheRowHeader_SaysItsWaitsAndCounts()
    {
        KanbanRowViewModel row = Kanban(Theseus(waiting: 4)).Rows[0];
        int done = row.Cells.Single(cell => cell.Column.Column == KanbanColumn.Done).Cards.Count;

        Assert.That(row.WaitsText, Is.EqualTo("◆ 4 waiting"));
        Assert.That(row.CountsText, Is.EqualTo($"Cards {row.Cards.Count() - done} open · {done} done"));
        Assert.That(row.AutomationName, Does.Contain("4 waiting for you"));
    }

    [Test]
    public void TheRowHeader_SaysWhereItsObjectivesStand()
    {
        ObjectiveTally tally = new([PlanState.Done, PlanState.UnderWay, PlanState.Next], 1, ["4.20 At a glance"]);
        KanbanRowViewModel row = Kanban(Theseus() with { Objectives = tally }).Rows[0];

        Assert.That(row.HasObjectives, Is.True);
        Assert.That(row.ObjectiveStates, Is.EqualTo(tally.States));
        Assert.That(row.ObjectivesText, Is.EqualTo("Objectives 1 done · 1 under way · 1 next · 1 waits on you"));
        Assert.That(row.UnderWayText, Is.EqualTo("Under way: 4.20 At a glance"));
        Assert.That(row.AutomationName, Does.Contain("Objectives 1 done"));
    }

    [Test]
    public void ACardWithASessionOnItsStage_NamesIt_AndFocusBringsThatCardForward()
    {
        List<string> focused = [];
        KanbanViewModel kanban = KanbanViewModel.Build([Theseus(), BuildYourMarket()], _views.Settings, _ => null, _ => { }, (_, _) => { },
            focused.Add);
        KanbanCardViewModel card = kanban.Cards.First(each => each.SessionCard is not null);

        card.FocusCommand.Execute(null);

        Assert.That(card.SessionText, Is.EqualTo($"⧉ {card.SessionCard!.Title}"));
        Assert.That(card.HasFocus, Is.True);
        Assert.That(focused, Is.EqualTo(new[] { card.SessionCard.Key }));
    }

    [Test]
    public void ACardWithNoSession_SaysSo_AndOffersNoFocus_AndADoneCardSaysNothing()
    {
        KanbanViewModel kanban = KanbanViewModel.Build([Theseus(), BuildYourMarket()], _views.Settings, _ => null, _ => { }, (_, _) => { },
            _ => { });
        KanbanCardViewModel idle = kanban.Cards.First(each => each.SessionCard is null && each.Column != KanbanColumn.Done);
        KanbanCardViewModel done = kanban.Cards.First(each => each.Column == KanbanColumn.Done);

        Assert.That((idle.SessionText, idle.HasFocus), Is.EqualTo(("No session running", false)));
        Assert.That(done.HasSessionText, Is.False);
    }

    [Test]
    public void APiecesSession_InItsChecks_IsItsRunningChecksCard_ElseItsOwn()
    {
        KanbanCardViewModel card = Kanban(Theseus(), BuildYourMarket()).Cards.First();
        PieceCard check = new("check-1", "Review of the step", "#000000", global::Theseus.Model.Domain.SessionLifecycle.Running);
        PieceOfWork piece = card.Box.Piece with { CheckCards = [check] };

        Assert.That(piece.StageSession(inChecks: true), Is.SameAs(check));
        Assert.That(piece.StageSession(inChecks: false), Is.EqualTo(card.Box.Piece.StageSession(inChecks: false)));
        Assert.That((piece with { CheckCards = [] }).StageSession(inChecks: true), Is.EqualTo(piece.StageSession(inChecks: false)));
    }

    [Test]
    public void ACardShowingAllDetails_ShowsItsObjectiveStagesAndWhoActs()
    {
        KanbanCardViewModel card = Kanban(BuildYourMarket()).Cards.First(each => each.Box.Piece.ObjectiveNumber is not null);

        card.IsAllDetails = true;

        Assert.That(card.ShowsDetails, Is.True);
        Assert.That(card.ShowsFace, Is.True);
        Assert.That(card.ObjectiveText, Does.StartWith($"Objective {card.Box.Piece.ObjectiveNumber} "));
        Assert.That(card.StageLabels, Is.EqualTo(card.Box.Stages.Select(stage => stage.Label)));
        Assert.That(card.WaitsText, Is.EqualTo($"Waits on: {card.Box.WhoActs}"));
    }

    [Test]
    public void ACard_StartsExpanded_AndSpaceStepsItCollapsedExpandedAllDetailsAndBack()
    {
        KanbanCardViewModel card = Kanban(Theseus()).Cards.First();
        List<KanbanCardSize> seen = [card.Size];

        for (int step = 0; step < 3; step++)
        {
            card.NextSizeCommand.Execute(null);
            seen.Add(card.Size);
        }

        Assert.That(seen, Is.EqualTo(new[] { KanbanCardSize.Expanded, KanbanCardSize.AllDetails, KanbanCardSize.Collapsed, KanbanCardSize.Expanded }));
    }

    [Test]
    public void ACollapsedCard_ShowsNeitherItsFaceNorItsDetails_AndItsSwitchPressesCollapsedAlone()
    {
        KanbanCardViewModel card = Kanban(Theseus()).Cards.First();

        card.IsCollapsed = true;

        Assert.That((card.ShowsFace, card.ShowsDetails), Is.EqualTo((false, false)));
        Assert.That((card.IsCollapsed, card.IsExpanded, card.IsAllDetails), Is.EqualTo((true, false, false)));
    }

    [Test]
    public void PressingTheSwitchesPressedButton_LeavesTheCardAsItIs()
    {
        KanbanCardViewModel card = Kanban(Theseus()).Cards.First();

        card.IsExpanded = false;

        Assert.That(card.Size, Is.EqualTo(KanbanCardSize.Expanded));
    }

    [Test]
    public void EachCardsSize_IsRememberedPerProjectNextRun_AndOthersStayExpanded()
    {
        KanbanViewModel kanban = Kanban(Theseus(), BuildYourMarket());
        KanbanCardViewModel first = kanban.Rows[0].Cards.First();
        KanbanCardViewModel other = kanban.Rows[1].Cards.First();
        first.IsCollapsed = true;
        other.IsAllDetails = true;

        KanbanViewModel again = Kanban(Theseus(), BuildYourMarket());

        Assert.That(again.Rows[0].Cards.First().Size, Is.EqualTo(KanbanCardSize.Collapsed));
        Assert.That(again.Rows[1].Cards.First().Size, Is.EqualTo(KanbanCardSize.AllDetails));
        Assert.That(again.Cards.Skip(1).Where(card => card != again.Rows[1].Cards.First()).Select(card => card.Size),
            Is.All.EqualTo(KanbanCardSize.Expanded));
    }

    [Test]
    public void CardsCollapsedExpandedAndAllDetails_SetEveryCard_PressTheirOwnButton_AndAreRemembered()
    {
        KanbanViewModel kanban = Kanban(Theseus(), BuildYourMarket());

        kanban.CollapseAllCardsCommand.Execute(null);
        Assert.That(kanban.Cards.Select(card => card.Size), Is.All.EqualTo(KanbanCardSize.Collapsed));
        Assert.That((kanban.AllCollapsed, kanban.AllExpanded, kanban.AllShowDetails), Is.EqualTo((true, false, false)));
        Assert.That(Kanban(Theseus(), BuildYourMarket()).AllCollapsed, Is.True, "remembered next run");

        kanban.ShowAllDetailsCommand.Execute(null);
        Assert.That(kanban.AllShowDetails, Is.True);

        kanban.Cards.First().IsCollapsed = true;
        Assert.That((kanban.AllCollapsed, kanban.AllExpanded, kanban.AllShowDetails), Is.EqualTo((false, false, false)), "mixed presses none");

        kanban.ExpandAllCardsCommand.Execute(null);
        Assert.That(kanban.AllExpanded, Is.True);
    }

    [Test]
    public void ResetColumns_LeavesCardSizesAlone()
    {
        KanbanViewModel kanban = Kanban(Theseus());
        kanban.CollapseAllCardsCommand.Execute(null);

        kanban.ResetColumnsCommand.Execute(null);

        Assert.That(Kanban(Theseus()).AllCollapsed, Is.True);
    }

    [Test]
    public void AColumnsCount_IsItsCardsAcrossEveryRow()
    {
        KanbanViewModel kanban = Kanban(Theseus(), BuildYourMarket());

        foreach (KanbanColumnViewModel column in kanban.Columns)
        {
            Assert.That(column.Count, Is.EqualTo(kanban.Cards.Count(card => card.Column == column.Column)), column.Name);
        }
    }

    [Test]
    public void DoneStartsCollapsed_AndACollapseOrResize_IsRememberedNextRun()
    {
        KanbanViewModel kanban = Kanban(Theseus());

        Assert.That(kanban.Columns.Single(column => column.Column == KanbanColumn.Done).IsCollapsed, Is.True);

        kanban.Columns.Single(column => column.Column == KanbanColumn.Done).ToggleCommand.Execute(null);
        kanban.Columns.Single(column => column.Column == KanbanColumn.Plan).Resize(300);
        kanban.Columns.Single(column => column.Column == KanbanColumn.Review).IsCollapsed = true;

        KanbanViewModel again = Kanban(Theseus());

        Assert.That(again.Columns.Where(column => column.IsCollapsed).Select(column => column.Column), Is.EqualTo(new[] { KanbanColumn.Review }));
        Assert.That(again.Columns.Single(column => column.Column == KanbanColumn.Plan).Width, Is.EqualTo(300));
    }

    [Test]
    public void ResetColumns_OpensEveryColumnAtItsDefault_CollapsesDone_AndIsRememberedNextRun()
    {
        KanbanViewModel kanban = Kanban(Theseus());
        kanban.Columns.Single(column => column.Column == KanbanColumn.Done).IsCollapsed = false;
        kanban.Columns.Single(column => column.Column == KanbanColumn.Review).IsCollapsed = true;
        kanban.Columns.Single(column => column.Column == KanbanColumn.Plan).Resize(300);
        kanban.Rows[0].IsFolded = true;

        kanban.ResetColumnsCommand.Execute(null);
        KanbanViewModel again = Kanban(Theseus());

        foreach (KanbanViewModel each in new[] { kanban, again })
        {
            Assert.That(each.Columns.Where(column => column.IsCollapsed).Select(column => column.Column), Is.EqualTo(new[] { KanbanColumn.Done }));
            Assert.That(each.Columns.Where(column => column.IsOpen).Select(column => column.Width), Is.All.EqualTo(KanbanLayout.DefaultWidth));
            Assert.That(each.Rows[0].IsFolded, Is.True, "folded rows are not columns, and stay folded");
        }
    }

    [Test]
    public void DraggingAnEdge_IsRememberedOnlyWhenTheDragEnds()
    {
        KanbanColumnViewModel plan = Kanban(Theseus()).Columns.Single(column => column.Column == KanbanColumn.Plan);

        plan.Drag(300);
        plan.Drag(320);

        Assert.That(plan.Width, Is.EqualTo(320));
        Assert.That(KanbanLayout.From(_views.Settings.Read()).WidthOf(KanbanColumn.Plan), Is.EqualTo(KanbanLayout.DefaultWidth));

        plan.EndDrag();

        Assert.That(KanbanLayout.From(_views.Settings.Read()).WidthOf(KanbanColumn.Plan), Is.EqualTo(320));
    }

    [Test]
    public void ACardsBranch_AndItsToolTip_NameTheSameBranch()
    {
        List<KanbanCardViewModel> branched = Kanban(Theseus(), BuildYourMarket()).Cards.Where(card => card.Box.Piece.Branch is { Length: > 0 } branch && branch != "none").ToList();

        Assert.That(branched, Is.Not.Empty);

        foreach (KanbanCardViewModel? card in branched)
        {
            Assert.That(card.BranchToolTip, Does.Contain(card.Box.Piece.Branch), card.Title);
        }
    }

    [Test]
    public void FitAll_FitsOnlyOpenColumns_WithinTheBounds()
    {
        KanbanViewModel kanban = Kanban(Theseus());

        kanban.FitAll(_ => 9000);

        Assert.That(kanban.Columns.Where(column => column.IsOpen).Select(column => column.Width), Is.All.EqualTo(KanbanLayout.MaxWidth));
        Assert.That(kanban.Columns.Single(column => column.Column == KanbanColumn.Done).Width, Is.EqualTo(KanbanLayout.CollapsedWidth));
    }

    [Test]
    public void AFoldedRow_IsRememberedNextRun()
    {
        Kanban(Theseus(), BuildYourMarket()).Rows[1].ToggleCommand.Execute(null);

        KanbanViewModel again = Kanban(Theseus(), BuildYourMarket());

        Assert.That(again.Rows.Select(row => row.IsFolded), Is.EqualTo(new[] { false, true }));
    }

    [Test]
    public void FoldAll_FoldsEveryRow()
    {
        KanbanViewModel kanban = Kanban(Theseus(), BuildYourMarket());

        kanban.FoldAllCommand.Execute(null);

        Assert.That(kanban.Rows.All(row => row.IsFolded), Is.True);
    }

    [Test]
    public void ARedraw_ShowsARowsNewWaits_OnTheSameRow()
    {
        KanbanViewModel kanban = Kanban(Theseus(), BuildYourMarket());
        KanbanRowViewModel row = kanban.Rows[0];

        Assert.That(kanban.TryUpdate(Kanban(Theseus(waiting: 2), BuildYourMarket())), Is.True);
        Assert.That(kanban.Rows[0], Is.SameAs(row));
        Assert.That(row.WaitsText, Is.EqualTo("◆ 2 waiting"));
    }

    [Test]
    public void ACard_IsNamedForScreenReaders_WithItsStateColumnAndProject()
    {
        KanbanCardViewModel card = Kanban(Theseus()).Cards.Single(each => each.Box.Name == "project-view");

        Assert.That(card.AutomationName, Is.EqualTo($"{card.Title}, Waiting for you, in Spec, Theseus"));
    }

    [Test]
    public void AProjectThatDoesNotRead_HasARowThatSaysWhy_AndNoCards()
    {
        KanbanRowViewModel row = Kanban(new KanbanProjectSource("broken", "broken", null) { Problem = "project.md does not read" }).Rows[0];

        Assert.That(row.CountsText, Is.EqualTo("project.md does not read"));
        Assert.That(row.Cards, Is.Empty);
        Assert.That(row.OpenCommand.CanExecute(null), Is.False);
    }

    [Test]
    public void AClosedProjectsRow_CannotOpenItsTab_ForItHasNone()
    {
        _views.Settings.Write(_views.Settings.Read() with { KanbanShowsClosed = true });

        KanbanRowViewModel row = Kanban(Theseus(putAway: "closed")).Rows[0];

        Assert.That((row.PutAwayText, row.OpenCommand.CanExecute(null)), Is.EqualTo(("closed", false)));
    }
}
