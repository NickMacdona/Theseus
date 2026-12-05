using Theseus.App.ViewModels;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The Report window: Accept waits until the report's end has been on screen, and Send back needs the user's reason, which
/// goes to the card.
/// </summary>
[TestFixture]
public class ReportWindowViewModelTests
{
    private readonly List<string> _accepted = [];
    private readonly List<(string Link, string Reason)> _sentBack = [];

    [SetUp]
    public void Clear()
    {
        _accepted.Clear();
        _sentBack.Clear();
    }

    private ReportWindowViewModel Window(string? gate = null, params string[] checks) =>
        new(new ReportToRead("lk-1", "Reports are read", @"C:\work\REPORT.md", gate, checks),
            link =>
            {
                _accepted.Add(link);

                return null;
            },
            (link, reason) =>
            {
                _sentBack.Add((link, reason));

                return reason == "refuse" ? new SendBackOutcome("That link is no longer on the board.", string.Empty)
                    : new SendBackOutcome(null, "Build is told with its next turn.");
            },
            _ => { });

    private static async Task<ReportWindowViewModel> Loaded(ReportWindowViewModel window)
    {
        await window.LoadAsync(_ => "# Report\n\nDelivers: 4.3.1\n");

        return window;
    }

    [Test]
    public async Task Accept_IsGreyedUntilTheEndHasBeenOnScreen_WhichTheFootLineSays()
    {
        ReportWindowViewModel window = await Loaded(Window());

        Assert.That((window.AcceptCommand.CanExecute(null), window.FootLine), Is.EqualTo((false, "Scroll to the end to accept")));

        window.HasReadToEnd = true;

        Assert.That((window.AcceptCommand.CanExecute(null), window.FootLine), Is.EqualTo((true, string.Empty)));
    }

    [Test]
    public async Task Accept_WaitsForEveryDiagram_ToDrawOrShowAsCode_WhichTheFootLineSays()
    {
        ReportWindowViewModel window = await Loaded(Window());
        window.DiagramsWaiting = 2;
        window.HasReadToEnd = true;

        Assert.That((window.AcceptCommand.CanExecute(null), window.FootLine), Is.EqualTo((false, "Accept waits for the diagrams to draw")));

        window.DiagramsWaiting -= 2;

        Assert.That((window.AcceptCommand.CanExecute(null), window.FootLine), Is.EqualTo((true, string.Empty)));
    }

    [Test]
    public async Task TheReport_IsReadOffTheWindowsThread_IntoBlocks_AndTitledWithTheCard()
    {
        ReportWindowViewModel window = Window();

        Assert.That(window.IsLoaded, Is.False);

        await Loaded(window);

        Assert.That(window.IsLoaded, Is.True);
        Assert.That(window.Blocks, Has.Count.EqualTo(2));
        Assert.That((window.Title, window.Path), Is.EqualTo(("Reports are read", @"C:\work\REPORT.md")));
    }

    [Test]
    public async Task Accepting_AcceptsTheLink_AndOffersNothingMore()
    {
        ReportWindowViewModel window = await Loaded(Window());
        window.HasReadToEnd = true;

        window.AcceptCommand.Execute(null);

        Assert.That(_accepted, Is.EqualTo(new[] { "lk-1" }));
        Assert.That((window.CanDecide, window.AcceptCommand.CanExecute(null), window.Notice), Is.EqualTo((false, false, "Accepted.")));
    }

    [Test]
    public async Task SendBack_NeedsAReason_ThenGivesItToTheCard()
    {
        ReportWindowViewModel window = await Loaded(Window());

        window.AskSendBackCommand.Execute(null);

        Assert.That(window.SendBackCommand.CanExecute(null), Is.False, "no reason, no send-back");

        window.Reason = "  the scenarios are another project's ";
        window.SendBackCommand.Execute(null);

        Assert.That(_sentBack, Is.EqualTo(new[] { ("lk-1", "the scenarios are another project's") }));
        Assert.That(window.Notice, Is.EqualTo("Sent back. Build is told with its next turn."));
        Assert.That(window.CanDecide, Is.False);
    }

    [Test]
    public async Task ASendBackRefused_SaysWhy_AndLeavesTheDecisionOpen()
    {
        ReportWindowViewModel window = await Loaded(Window());
        window.AskSendBackCommand.Execute(null);
        window.Reason = "refuse";

        window.SendBackCommand.Execute(null);

        Assert.That((window.Notice, window.CanDecide), Is.EqualTo(("That link is no longer on the board.", true)));
    }

    [Test]
    public async Task AReportSomeoneElseDecides_IsReadOnly_AndSaysWho()
    {
        ReportWindowViewModel window = await Loaded(Window("Theseus accepts it once its review and tests converge."));
        window.HasReadToEnd = true;

        Assert.That((window.CanDecide, window.AcceptCommand.CanExecute(null)), Is.EqualTo((false, false)));
        Assert.That(window.FootLine, Is.EqualTo("Theseus accepts it once its review and tests converge."));
    }

    [Test]
    public void AFinishedReport_ShowsEachStepsChecks()
    {
        ReportWindowViewModel window = Window(null, "Build: Review: 2 passes, 3 findings, all fixed · Tests: 4,612 run, 0 failed");

        Assert.That((window.HasChecks, window.Checks), Is.EqualTo((true, "Build: Review: 2 passes, 3 findings, all fixed · Tests: 4,612 run, 0 failed")));
    }

    private static ReportWindowViewModel Finished(bool ticksCriteria) =>
        new(new ReportToRead("lk-1", "Reports are read", @"C:\work\REPORT.md", null, []) { TicksCriteria = ticksCriteria },
            _ => null, (_, _) => new SendBackOutcome(null, string.Empty), _ => { });

    [Test]
    public async Task AFinishedReportWhoseDeliversLineNamesNoCriterion_SaysSoBeforeAccept()
    {
        ReportWindowViewModel window = Finished(ticksCriteria: true);

        await window.LoadAsync(_ => "**Delivers:** the plan, read top to bottom\n\n# Report\n");

        Assert.That(window.NamesNoCriteria, Is.True);
        Assert.That(ReportWindowViewModel.NoCriteriaWarning, Is.EqualTo("This report names no criteria, so accepting it ticks nothing."));
    }

    [Test]
    public async Task AFinishedReportThatNamesItsCriteria_SaysNothingMore()
    {
        ReportWindowViewModel window = Finished(ticksCriteria: true);

        await window.LoadAsync(_ => "Delivers: 4.15.1, 4.15.2\n\n# Report\n");

        Assert.That(window.NamesNoCriteria, Is.False);
    }

    [Test]
    public async Task AReportBetweenSteps_IsNotWarned_SinceAcceptingItTicksNothingAnyway()
    {
        ReportWindowViewModel window = Finished(ticksCriteria: false);

        await window.LoadAsync(_ => "# Report\n");

        Assert.That(window.NamesNoCriteria, Is.False);
    }
}
