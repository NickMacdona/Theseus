using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Domain;
using Theseus.Model.Links;

namespace Theseus.Tests.ViewModels;

[TestFixture]
public class ChainsViewModelTests
{
    private static readonly DateTimeOffset Nine = new(2026, 10, 21, 9, 0, 0, TimeSpan.Zero);

    private string _directory = string.Empty;
    private LinkBook _book = null!;
    private List<WorkstreamCardViewModel> _cards = null!;
    private int _changes;
    private ChainsViewModel _chains = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"theseus-chains-{Guid.NewGuid():N}");
        _book = new LinkBook(new LinkStateStore(Path.Combine(_directory, "links.json")), new FixedClock(Nine));
        _cards = [Card("auth-research"), Card("token-spike"), Card("auth-implementation")];
        _changes = 0;
        _chains = new ChainsViewModel(_book, () => _cards, () => BriefFolder.DefaultName, () => _changes++, _ => { });
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Test]
    public void Update_GivesEveryCardItsLinkLine()
    {
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-implementation", output: @"C:\work\REPORT.md");

        _chains.Update();

        Assert.That(Find("auth-implementation").LinkLine, Is.EqualTo("⧗ waits on token-spike · ↑ from token-spike"));
        Assert.That(Find("auth-research").LinkLine, Is.Empty);
    }

    [Test]
    public void FoldAll_FoldsEveryRow_AndUnfoldAll_OpensThemAgain()
    {
        // Walkthrough row 11 (project-view-usability): "would benefit from a collapse all, open all"; W17 names them Fold and Unfold.
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-implementation");
        _chains.Update();
        List<ChainNodeViewModel> rows = [.. Flatten(_chains.Roots)];

        Assert.That(rows, Has.Count.EqualTo(3));
        Assert.That(rows.Select(row => row.IsExpanded), Is.All.True, "a new tree opens unfolded");

        _chains.FoldAllCommand.Execute(null);

        Assert.That(rows.Select(row => row.IsExpanded), Is.All.False);

        _chains.UnfoldAllCommand.Execute(null);

        Assert.That(rows.Select(row => row.IsExpanded), Is.All.True);
    }

    private static IEnumerable<ChainNodeViewModel> Flatten(IEnumerable<ChainNodeViewModel> nodes) =>
        nodes.SelectMany(node => new[] { node }.Concat(Flatten(node.Children)));

    [Test]
    public void Update_PutsAChildUnderTheCardThatHandedOverToIt()
    {
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");

        _chains.Update();

        Assert.That(_chains.Roots.Single().Key, Is.EqualTo("auth-research"));
        Assert.That(_chains.Roots.Single().Children.Single().Key, Is.EqualTo("token-spike"));
    }

    [Test]
    public void Update_NestsEachStageUnderTheOneBefore()
    {
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-implementation");

        _chains.Update();

        ChainNodeViewModel spike = _chains.Roots.Single().Children.Single();
        Assert.That(spike.Key, Is.EqualTo("token-spike"));
        Assert.That(spike.Children.Single().Key, Is.EqualTo("auth-implementation"));
    }

    [Test]
    public void Update_ShowsAReportBackAsALineAndNeverAsNesting()
    {
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");
        _book.Add(LinkKind.ReportsBack, "token-spike", "auth-research", output: @"C:\work\REPORT.md");

        _chains.Update();

        ChainNodeViewModel spike = _chains.Roots.Single().Children.Single();
        Assert.That(spike.Children, Is.Empty);
        Assert.That(spike.ReportsBack, Is.EqualTo("↩ reports back to auth-research ⧗"));
    }

    [Test]
    public void Update_ListsAndCountsReadyCards()
    {
        Link link = _book.Add(LinkKind.HandsOver, "token-spike", "auth-implementation", output: @"C:\work\REPORT.md").Link!;
        _book.Satisfy(link.Id, "read it");

        _chains.Update();

        Assert.That(_chains.Ready.Single().Key, Is.EqualTo("auth-implementation"));
        Assert.That(_chains.ButtonText, Is.EqualTo("Chains · 1 ready"));
        Assert.That(Find("auth-implementation").IsLinkReady, Is.True);
    }

    [Test]
    public void AddLink_MakesTheLinkChosenInTheDrawerAndRefreshesTheBoard()
    {
        _chains.Update();
        _chains.ShowFor("auth-implementation");
        _chains.Kind = LinkKindChoice.All.Single(choice => choice is { Kind: LinkKind.HandsOver, ThisCardIsFrom: false });
        _chains.Target = _chains.Targets.Single(target => target.Key == "token-spike");

        _chains.AddLinkCommand.Execute(null);

        Assert.That(_book.Active.Single(), Has.Property(nameof(Link.From)).EqualTo("token-spike")
            .And.Property(nameof(Link.To)).EqualTo("auth-implementation"));
        Assert.That(_chains.Output, Is.Empty, "the suggestion is cleared once the link is made");
        Assert.That(_changes, Is.EqualTo(1));
    }

    [Test]
    public void Kind_SuggestsTheUpstreamsReportUnderItsOwnWorkingDirectory()
    {
        _chains.ShowFor("auth-implementation");
        _chains.Kind = LinkKindChoice.All.Single(choice => choice is { Kind: LinkKind.HandsOver, ThisCardIsFrom: false });

        _chains.Target = _chains.Targets.Single(target => target.Key == "token-spike");

        Assert.That(_chains.Output, Is.EqualTo(BriefFolder.ReportPath(@"C:\work", BriefFolder.DefaultName, "token-spike")));
    }

    [Test]
    public void Target_ReplacesTheSuggestionWhenAnotherUpstreamIsChosen()
    {
        _chains.ShowFor("auth-implementation");
        _chains.Kind = LinkKindChoice.All.Single(choice => choice is { Kind: LinkKind.HandsOver, ThisCardIsFrom: false });
        _chains.Target = _chains.Targets.Single(target => target.Key == "token-spike");

        _chains.Target = _chains.Targets.Single(target => target.Key == "auth-research");

        Assert.That(_chains.Output, Is.EqualTo(BriefFolder.ReportPath(@"C:\work", BriefFolder.DefaultName, "auth-research")));
    }

    [Test]
    public void Target_KeepsADocumentTypedByHand()
    {
        _chains.ShowFor("auth-implementation");
        _chains.Kind = LinkKindChoice.All.Single(choice => choice is { Kind: LinkKind.HandsOver, ThisCardIsFrom: false });
        _chains.Target = _chains.Targets.Single(target => target.Key == "token-spike");
        _chains.Output = @"C:\work\notes\spike.md";

        _chains.Target = _chains.Targets.Single(target => target.Key == "auth-research");

        Assert.That(_chains.Output, Is.EqualTo(@"C:\work\notes\spike.md"));
    }

    [Test]
    public void AddLink_SaysWhyALinkWasRefused()
    {
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-implementation");
        _chains.Update();
        _chains.ShowFor("token-spike");
        _chains.Kind = LinkKindChoice.All.Single(choice => choice is { Kind: LinkKind.HandsOver, ThisCardIsFrom: false });
        _chains.Target = _chains.Targets.Single(target => target.Key == "auth-implementation");

        _chains.AddLinkCommand.Execute(null);

        Assert.That(_chains.LinkRefusal, Does.Contain("ancestor"));
        Assert.That(_changes, Is.Zero);
    }

    [Test]
    public void FollowedOn_RecordsTheHandOverAndAReportBackForAFollowOn()
    {
        _chains.FollowedOn("auth-research", "token-spike", @"C:\work\proposals\token-spike\REPORT.md");

        Assert.That(_book.Active.Select(link => (link.Kind, link.From, link.To)), Is.EquivalentTo(new[]
        {
            (LinkKind.HandsOver, "auth-research", "token-spike"),
            (LinkKind.ReportsBack, "token-spike", "auth-research"),
        }));
        Assert.That(_book.Active.Single(link => link.Kind == LinkKind.HandsOver).Output, Is.Null,
            "a follow-on starts from what Nigel wrote for it, so it waits on nothing");
    }

    [Test]
    public void ShowFor_ListsTheCardsLinksForTheDrawer()
    {
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");
        _chains.Update();

        _chains.ShowFor("token-spike");

        Assert.That(_chains.Related.Single().Description, Is.EqualTo("Takes over from auth-research"));
        Assert.That(_chains.Targets.Select(target => target.Key), Does.Not.Contain("token-spike"));
    }

    [Test]
    public void ShowFor_GroupsTheLinksByWhichWayTheyRun()
    {
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-implementation");
        _book.Add(LinkKind.ReportsBack, "token-spike", "auth-research", output: @"C:\work\a.md");
        _book.Add(LinkKind.ReportsBack, "auth-implementation", "token-spike", output: @"C:\work\b.md");
        _chains.Update();

        _chains.ShowFor("token-spike");

        Assert.That(_chains.Parents.Single().OtherKey, Is.EqualTo("auth-research"));
        Assert.That(_chains.Children.Single().OtherKey, Is.EqualTo("auth-implementation"));
        Assert.That(_chains.Inputs.Single().OtherKey, Is.EqualTo("auth-implementation"));
        Assert.That(_chains.Outputs.Single().OtherKey, Is.EqualTo("auth-research"));
    }

    [Test]
    public void AddLink_ClosesTheFormOnceTheLinkIsMade()
    {
        _chains.Update();
        _chains.ShowFor("auth-implementation");
        _chains.BeginAddLinkCommand.Execute(null);
        _chains.Target = _chains.Targets.Single(target => target.Key == "token-spike");

        _chains.AddLinkCommand.Execute(null);

        Assert.That(_chains.IsAddingLink, Is.False);
    }

    [Test]
    public void AddLink_KeepsTheFormOpenWhenTheLinkIsRefused()
    {
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");
        _chains.Update();
        _chains.ShowFor("token-spike");
        _chains.BeginAddLinkCommand.Execute(null);
        _chains.Kind = LinkKindChoice.All.Single(choice => choice is { Kind: LinkKind.HandsOver, ThisCardIsFrom: false });
        _chains.Target = _chains.Targets.Single(target => target.Key == "auth-implementation");

        _chains.AddLinkCommand.Execute(null);

        Assert.That(_chains.IsAddingLink, Is.True);
        Assert.That(_chains.LinkRefusal, Does.Contain("already hands over to token-spike"));
    }

    [Test]
    public void CancelAddLink_ClosesTheFormAndForgetsTheChoice()
    {
        _chains.ShowFor("auth-implementation");
        _chains.BeginAddLinkCommand.Execute(null);
        _chains.Target = _chains.Targets.Single(target => target.Key == "token-spike");

        _chains.CancelAddLinkCommand.Execute(null);

        Assert.That(_chains.IsAddingLink, Is.False);
        Assert.That(_chains.Target, Is.Null);
    }

    [Test]
    public void ShowFor_ClosesAFormLeftOpenOnAnotherCard()
    {
        _chains.ShowFor("auth-implementation");
        _chains.BeginAddLinkCommand.Execute(null);

        _chains.ShowFor("token-spike");

        Assert.That(_chains.IsAddingLink, Is.False);
    }

    [Test]
    public void Deleted_RemovesTheCardsLinksAndKeepsItsKeyTaken()
    {
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");

        _chains.Deleted("token-spike");

        Assert.That(_book.Active, Is.Empty);
        Assert.That(_chains.TakenKeys, Does.Contain("token-spike"));
    }

    [Test]
    public void HasNothingThroughWhichItCouldLaunchASession()
    {
        IEnumerable<Type> dependencies = typeof(ChainsViewModel).GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .Select(parameter => parameter.ParameterType)
            .Concat(typeof(ChainsViewModel)
                .GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Select(field => field.FieldType));

        Assert.That(dependencies, Has.None.AssignableTo(typeof(LaunchCoordinator))
            .And.None.EqualTo(typeof(ShellViewModel))
            .And.None.AssignableTo(typeof(IProcessRunner)));
    }

    [Test]
    public void Update_PutsAReportUnderNeedsYouAndCountsItOnTheButton()
    {
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\REPORT.md");
        _book.Report("token-spike", "session-1", [], @"C:\work\REPORT.md", "Found it.", "partial");

        _chains.Update();

        NeedsYouRowViewModel row = _chains.NeedsYou.Single();
        Assert.That(row.IsReported, Is.True);
        Assert.That(row.Detail, Does.Contain("verdict partial"));
        Assert.That(_chains.ButtonText, Is.EqualTo("Chains · 1 waiting for you"));
        Assert.That(Find("auth-research").LinkLine, Does.Contain("1 to confirm"));
        Assert.That(Find("token-spike").LinkLine, Does.Contain("reported"));
    }

    [Test]
    public void AReportToConfirm_CountsOnTheWaitingTab_AndTurnsTheButtonAmber()
    {
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\REPORT.md");
        _book.Report("token-spike", "session-1", [], @"C:\work\REPORT.md", "Found it.", "partial");

        _chains.Update();

        Assert.Multiple(() =>
        {
            Assert.That(_chains.WaitingForYou.TabText, Is.EqualTo("Waiting for you (1)"));
            Assert.That(_chains.BadgeCount, Is.EqualTo(1));
            Assert.That(_chains.IsUrgent, Is.True);
        });
    }

    [Test]
    public void QuestionsAndProjects_AddToWhatWaits_AndTheButtonSaysHowMany()
    {
        _chains.WaitingForYou.SetQuestions([new WaitingQuestionRow("token-spike", "Token spike", "Which store?", Nine, null)]);
        _chains.WaitingForYou.SetProjects([new WaitingProjectRow("site", "Site", 2, null), new WaitingProjectRow("idle", "Idle", 0, null)]);

        Assert.Multiple(() =>
        {
            Assert.That(_chains.WaitingForYou.Count, Is.EqualTo(3));
            Assert.That(_chains.WaitingForYou.Projects.Select(project => project.Name), Is.EqualTo(new[] { "site" }), "a project with nothing waiting is not listed");
            Assert.That(_chains.ButtonText, Is.EqualTo("Chains · 3 waiting for you"));
        });
    }

    [Test]
    public void ThePanel_OpensOnWaitingForYou_WhenAnythingWaits_AndOnTheChainsOtherwise()
    {
        _chains.IsOpen = true;
        bool emptyOpensOnChains = _chains.IsChainsTabShown;
        _chains.IsOpen = false;
        _chains.WaitingForYou.SetQuestions([new WaitingQuestionRow("token-spike", "Token spike", "Which store?", Nine, null)]);

        _chains.IsOpen = true;

        Assert.Multiple(() =>
        {
            Assert.That(emptyOpensOnChains, Is.True);
            Assert.That(_chains.IsWaitingTabShown, Is.True);
        });
    }

    [Test]
    public void TheChainsTab_CountsChains_NotTheirCards()
    {
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-implementation");

        _chains.Update();

        Assert.That(_chains.ChainsTabText, Is.EqualTo("Chains (1)"));
    }

    [Test]
    public void WaitingForYou_OpensTheSidePanel_OnThatTab()
    {
        _chains.ShowWaitingTabCommand.Execute(null);

        Assert.That(_chains.IsOpen && _chains.IsWaitingTabShown && !_chains.IsChainsTabShown, Is.True);
    }

    [Test]
    public void NeitherTab_IsShown_WhileTheSidePanelShowsLocks()
    {
        _chains.ShowWaitingTabCommand.Execute(null);

        _chains.IsOpen = false;

        Assert.That(_chains.IsWaitingTabShown || _chains.IsChainsTabShown, Is.False);
    }

    [Test]
    public void SwitchingTabs_ShowsOneAtATime()
    {
        _chains.ShowWaitingTabCommand.Execute(null);
        bool waiting = _chains.IsWaitingTabShown && !_chains.IsChainsTabShown;

        _chains.ShowChainsTabCommand.Execute(null);

        Assert.That(waiting && _chains.IsChainsTabShown && !_chains.IsWaitingTabShown, Is.True);
    }

    [Test]
    public void NoReportYet_AfterACleanStopNeverReachesNeedsYou()
    {
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\REPORT.md");
        Find("token-spike").LastStartedUtc = Nine.AddHours(1);

        _chains.Update();

        Assert.That(_chains.NeedsYou, Is.Empty);
        Assert.That(Find("token-spike").LinkLine, Does.Contain("no report yet"));
    }

    [Test]
    public void AReportLost_ReachesNeedsYou()
    {
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\REPORT.md");
        Find("token-spike").LastStartedUtc = Nine.AddHours(1);
        Find("token-spike").LastRunCrashed = true;

        _chains.Update();

        Assert.That(_chains.NeedsYou.Single().IsLost, Is.True);
        Assert.That(_chains.NeedsYou.Single().Detail, Does.Contain("ended unexpectedly"));
    }

    [Test]
    public void ReadingAReport_OpensItInTheReportWindow_AndDecidesNothing()
    {
        List<string> opened = [];
        _chains.OpenReport = opened.Add;
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\REPORT.md");
        _book.Report("token-spike", "session-1", [], @"C:\work\REPORT.md", "Found it.", "go");
        _chains.Update();

        _chains.NeedsYou.Single().OpenReportCommand.Execute(null);

        Assert.That(opened, Is.EqualTo(new[] { _book.Active.Single().Id }));
        Assert.That(_book.Active.Single().SatisfiedUtc, Is.Null);
    }

    [Test]
    public void Confirm_FromTheReportWindow_SatisfiesTheLink_AndSaysSo()
    {
        List<Link> confirmed = [];
        _chains.ReportConfirmed = confirmed.Add;
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\REPORT.md");
        _book.Report("token-spike", "session-1", [], @"C:\work\REPORT.md", "Half of it.", "partial");
        _chains.Update();

        Assert.That(_chains.Confirm(_book.Active.Single().Id), Is.Null);
        Assert.That(_book.Active.Single().SatisfiedBy, Is.EqualTo(LinkBook.ConfirmedReport));
        Assert.That(confirmed, Has.Count.EqualTo(1));
    }

    [Test]
    public void AcceptBetweenSteps_SatisfiesTheLink_SayingTheseusAcceptedIt()
    {
        List<Link> confirmed = [];
        _chains.ReportConfirmed = confirmed.Add;
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\REPORT.md");
        _book.Report("token-spike", "session-1", [], @"C:\work\REPORT.md", "Done.", "done");

        Assert.That(_chains.AcceptBetweenSteps(_book.Active.Single().Id), Is.Null);
        Assert.That(_book.Active.Single().SatisfiedBy, Is.EqualTo(LinkBook.AcceptedBetweenSteps));
        Assert.That(confirmed, Has.Count.EqualTo(1), "the card it went to is told, as for the user's own acceptance");
    }

    [Test]
    public void AReportTheseusAccepts_IsNotListedUnderNeedsYou()
    {
        _chains.IsOwnersToAccept = _ => false;
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\REPORT.md");
        _book.Report("token-spike", "session-1", [], @"C:\work\REPORT.md", "Done.", "done");

        _chains.Update();

        Assert.That(_chains.NeedsYou, Is.Empty);
    }

    [Test]
    public void ACardSentBack_LeadsItsLinkLineWithTheReason()
    {
        _chains.SentBackOf = key => key == "token-spike" ? "Sent back: the scenarios are another project's" : null;
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\REPORT.md");

        _chains.Update();

        Assert.That(Find("token-spike").LinkLine, Does.StartWith("Sent back: the scenarios are another project's · "));
        Assert.That(Find("auth-research").LinkLine, Does.Not.Contain("Sent back"));
    }

    [Test]
    public void NotYet_LeavesTheReportReportedAndMovesItLast()
    {
        _cards.Add(Card("cache-spike"));
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\A.md");
        _book.Add(LinkKind.HandsOver, "auth-research", "cache-spike");
        _book.Add(LinkKind.ReportsBack, "cache-spike", "auth-research", output: @"C:\work\B.md");
        _book.Report("token-spike", "session-1", [], @"C:\work\A.md", "A.", null);
        _book.Report("cache-spike", "session-2", [], @"C:\work\B.md", "B.", null);
        _chains.Update();
        NeedsYouRowViewModel first = _chains.NeedsYou[0];

        first.NotYetCommand.Execute(null);

        Assert.That(_chains.NeedsYou.Last().Link.Id, Is.EqualTo(first.Link.Id));
        Assert.That(_chains.NeedsYou.Last().IsSetAside, Is.True);
        Assert.That(_book.Active.All(link => link.SatisfiedUtc is null), Is.True);
    }

    [Test]
    public void ASetAsideReport_SaysSoBesideItsGreyedButton()
    {
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\REPORT.md");
        _book.Report("token-spike", "session-1", [], @"C:\work\REPORT.md", "Half of it.", "partial");
        _chains.Update();
        NeedsYouRowViewModel row = _chains.NeedsYou.Single();

        Assert.That(row.SetAsideText, Is.Empty);

        row.NotYetCommand.Execute(null);

        NeedsYouRowViewModel setAside = _chains.NeedsYou.Single();
        Assert.That(setAside.SetAsideText, Is.EqualTo("Set aside: still unconfirmed"),
            "git-22, 2026-11-23: a greyed Not yet said nothing of what had happened");
        Assert.That(setAside.NotYetCommand.CanExecute(null), Is.False, "the button keeps its label and is greyed (W17, A8)");
    }

    [Test]
    public void Reject_WithAReason_TakesTheReportOutOfNeedsYou()
    {
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\REPORT.md");
        _book.Report("token-spike", "session-1", [], @"C:\work\REPORT.md", "Wrong scenarios.", "partial");
        _chains.Update();

        Assert.That(_chains.Reject(_book.Active.Single().Id, "it ran another project's scenarios"), Is.Null);
        Assert.That(_book.Active.Single().Rejection!.Reason, Is.EqualTo("it ran another project's scenarios"));
        Assert.That(_book.Active.Single().SatisfiedUtc, Is.Null);
        Assert.That(_chains.NeedsYou, Is.Empty);
    }

    [Test]
    public void ReportArrived_IsToldOnceForANewReportAndNotForOnesAlreadyThere()
    {
        _book.Add(LinkKind.HandsOver, "token-spike", "auth-research", output: @"C:\work\REPORT.md");
        _book.Add(LinkKind.HandsOver, "auth-research", "auth-implementation");
        _book.Add(LinkKind.ReportsBack, "auth-implementation", "auth-research", output: @"C:\work\OTHER.md");
        _book.Report("token-spike", "session-1", [], @"C:\work\REPORT.md", "Old.", null);
        List<string> told = new List<string>();
        _chains.ReportArrived = told.Add;
        _chains.Update();

        _book.Report("auth-implementation", "session-2", [], @"C:\work\OTHER.md", "New.", "go");
        _chains.Update();
        _chains.Update();

        Assert.That(told, Is.EqualTo(new[] { "auth-implementation reported to auth-research (go). Confirm it in Chains." }));
    }

    [Test]
    public void Highlight_OutlinesOnlyTheCardsLinkedToTheOneUnderThePointer()
    {
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");
        _chains.Update();

        _chains.Highlight("auth-research");

        Assert.That(Find("token-spike").IsLinkHighlighted, Is.True);
        Assert.That(Find("auth-implementation").IsLinkHighlighted, Is.False);
        Assert.That(Find("auth-research").IsLinkHighlighted, Is.False);

        _chains.Highlight(null);

        Assert.That(_cards.Any(card => card.IsLinkHighlighted), Is.False);
    }

    private WorkstreamCardViewModel Find(string key) => _cards.Single(card => card.Key == key);

    [Test]
    public void ARowWithASession_HasFocusAndItsMark_OneClickToItsTab()
    {
        // Nigel, 2026-11-23: the tree, the details, Overview, then Focus: four clicks to reach a card's tab.
        List<string> focused = new List<string>();
        _chains.FocusCard = focused.Add;
        _cards[0].Lifecycle = SessionLifecycle.NeedsAttention;
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");

        _chains.Update();
        ChainNodeViewModel running = _chains.Roots.Single();
        ChainNodeViewModel stopped = running.Children.Single();
        running.Focus!.Execute(null);

        Assert.Multiple(() =>
        {
            Assert.That(running.Session, Is.EqualTo("◆ waiting"));
            Assert.That(focused, Is.EqualTo(new[] { "auth-research" }));
            Assert.That(stopped.HasFocus, Is.False);
            Assert.That(stopped.Session, Is.Empty);
        });
    }

    [Test]
    public void TwoRowsWithTheSameTitle_ShowTheirKeys()
    {
        _cards = [Card("verify-search", "Verify: Search"), Card("verify-search-2", "Verify: Search"), Card("search")];
        _book.Add(LinkKind.HandsOver, "search", "verify-search");
        _book.Add(LinkKind.HandsOver, "search", "verify-search-2");

        _chains.Update();
        List<ChainNodeViewModel> rows = _chains.Roots.SelectMany(root => root.Children.Prepend(root)).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(rows.Single(row => row.Key == "verify-search").Copy, Is.EqualTo("verify-search"));
            Assert.That(rows.Single(row => row.Key == "verify-search-2").Copy, Is.EqualTo("verify-search-2"));
            Assert.That(rows.Single(row => row.Key == "search").Copy, Is.Empty);
        });
    }

    [Test]
    public void ASessionsTurn_UpdatesItsRowInPlace_WithoutRebuildingTheTree()
    {
        // Review of item 8: a rebuild on every turn lost the tree's selection and folds.
        _chains.FocusCard = _ => { };
        _cards[0].Lifecycle = SessionLifecycle.Running;
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");
        _chains.Update();
        ChainNodeViewModel row = _chains.Roots.Single();

        _cards[0].Lifecycle = SessionLifecycle.Idle;
        _chains.Update();

        Assert.Multiple(() =>
        {
            Assert.That(_chains.Roots.Single(), Is.SameAs(row));
            Assert.That(row.Session, Is.EqualTo("○ idle"));
            Assert.That(row.HasFocus, Is.True);
        });
    }

    [Test]
    public void ALaunchingCard_ShowsItsMark_ButNoFocusYet()
    {
        _chains.FocusCard = _ => { };
        _cards[0].Lifecycle = SessionLifecycle.Launching;
        _book.Add(LinkKind.HandsOver, "auth-research", "token-spike");

        _chains.Update();

        Assert.That((_chains.Roots.Single().Session, _chains.Roots.Single().HasFocus), Is.EqualTo(("● running", false)));
    }

    private static WorkstreamCardViewModel Card(string key, string title) =>
        new(new Workstream(key, title, "#208DD7", false, @"C:\work", [], "Carry on.", 0, "New", false, false,
            false, null, [], null, Nine));

    private static WorkstreamCardViewModel Card(string key) =>
        new(new Workstream(key, key, "#208DD7", false, @"C:\work", [], "Carry on.", 0, "New", false, false,
            false, null, [], null, Nine));

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }
}
