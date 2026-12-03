using System.Reflection;
using System.Windows.Input;
using Theseus.App.ViewModels;
using Theseus.Model.Projects;
using Theseus.Model.Settings;
using Theseus.Model.Waits;
using Theseus.Tests.Projects;
using static Theseus.Tests.Projects.ScaleFixtures;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The Waits window: each wait a question with its answers on its row, no ticks and no
/// command bar; every answer clears its wait and is recorded; later asks are under Later; what others settle is theirs.
/// </summary>
[TestFixture]
[Apartment(ApartmentState.STA)]
public class WaitsWindowTests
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

    private string Path => System.IO.Path.Combine(_folder.Home(Large), "project.md");

    private string FileText => File.ReadAllText(Path);

    private static WaitItemViewModel Line(IEnumerable<WaitItemViewModel> lines, string question) =>
        lines.Single(line => line.Question.StartsWith(question, StringComparison.Ordinal));

    private static WaitAnswerViewModel Answer(WaitItemViewModel line, string label) => line.Answers.Single(answer => answer.Label == label);

    // The large project with one ask rewritten as a question with options, read again without writing the fixture over it.
    private ProjectViewModel WithOptions()
    {
        _views.Large();
        File.WriteAllText(Path, FileText.Replace($"Waiting: owner: {OwnAsk(0)}\n",
            "Waiting: owner: Which threshold should objective 0.1 use? [Ten seconds | One minute]\n", StringComparison.Ordinal));

        return _views.Large(write: false);
    }

    [Test]
    public void TheWindow_HasNoTicksAndNoCommandBar_OnlyRowsWithTheirOwnAnswers()
    {
        IEnumerable<PropertyInfo> commands = typeof(WaitsViewModel).GetProperties().Where(property => typeof(ICommand).IsAssignableFrom(property.PropertyType));

        Assert.That(commands, Is.Empty, "no Answer…, Mark done, Reassign, Select all or Clear acting on ticked rows");
        Assert.That(_views.Large().WaitsWindow().Today, Has.All.Property(nameof(WaitItemViewModel.HasButton)).True);
    }

    [Test]
    public void AnAskWithOptions_HasAButtonForEachOption_ThenNotNow_ThenOwnWordsLast()
    {
        WaitItemViewModel line = Line(WithOptions().Waits, "Which threshold should objective 0.1 use?");

        // His own words are a last resort, below every choice.
        Assert.That(line.Answers.Select(answer => answer.Label),
            Is.EqualTo(new[] { "Ten seconds", "One minute", "Not now: ask me when phase 1 starts", WaitQuestions.OwnWordsLabel }));
        Assert.That(line.Why, Does.StartWith("Holds up objective 0.1"));
    }

    [Test]
    public void PressingAnOption_RecordsTheAnswer_AndTakesTheAskOff_SoItIsNotAskedAgain()
    {
        ProjectViewModel view = WithOptions();

        Answer(Line(view.Waits, "Which threshold"), "Ten seconds").Command.Execute(null);

        Assert.That(FileText, Does.Contain("Answered: Which threshold should objective 0.1 use? → Ten seconds | owner"));
        Assert.That(FileText, Does.Not.Contain("Which threshold should objective 0.1 use? [Ten seconds"));
        Assert.That(_views.Large(write: false).Waits.Select(line => line.Question), Has.None.StartsWith("Which threshold"));
    }

    [Test]
    public void AnsweringInOwnWords_RecordsThem_AndCoversEveryCriterionTheAskWasOn()
    {
        ProjectViewModel view = _views.Large();
        _views.Answers.Enqueue("Ana runs them");

        Answer(Line(view.Waits, SharedAsk), WaitQuestions.OwnWordsLabel).Command.Execute(null);

        Assert.That(FileText, Does.Contain($"Answered: {SharedAsk} → Ana runs them"));
        Assert.That(_views.Large(write: false).Waits.Select(line => line.Question), Has.None.StartsWith(SharedAsk),
            "the shared ask on every criterion in the phases under way is cleared at once");
    }

    [Test]
    public void OwnWords_Cancelled_WritesNothing()
    {
        ProjectViewModel view = _views.Large();
        string before = FileText;

        Answer(Line(view.Waits, SharedAsk), WaitQuestions.OwnWordsLabel).Command.Execute(null);

        Assert.That(FileText, Is.EqualTo(before));
    }

    [Test]
    public void NotNow_MovesTheAskUnderLater_UntilItsPhase_AndRecordsIt()
    {
        ProjectViewModel view = WithOptions();

        Answer(Line(view.Waits, "Which threshold"), "Not now: ask me when phase 1 starts").Command.Execute(null);
        ProjectViewModel after = _views.Large(write: false);

        Assert.That(FileText, Does.Contain("Which threshold should objective 0.1 use? [Ten seconds | One minute] (from phase 1)"));
        Assert.That(FileText, Does.Contain("Not now, asked again when phase 1 starts: Which threshold"));
        Assert.That(after.Waits.Select(line => line.Question), Has.None.StartsWith("Which threshold"));
        Assert.That(after.WaitsWindow().Later.Select(line => line.Question), Has.One.StartsWith("Which threshold"));
        List<string> labels = Line(after.WaitsWindow().Later, "Which threshold").Answers.Select(answer => answer.Label).ToList();
        Assert.That(labels, Has.Member("Ten seconds"), "it can still be answered early");
        Assert.That(labels, Has.None.StartsWith("Not now"), "it is already put off");
    }

    [Test]
    public void LaterAsks_AreNotCountedAsToday_AndTheWindowSaysHowManyAreLater()
    {
        ProjectViewModel view = _views.Large();
        WaitsViewModel window = view.WaitsWindow();

        Assert.That(window.Today, Has.Count.EqualTo(view.Waits.Count));
        Assert.That(window.Later, Has.Count.EqualTo(view.Phases.Sum(phase => phase.Held.Count)));
        Assert.That(window.Later.Select(line => line.Item), Has.None.Matches<WaitItem>(item => view.Waits.Any(today => today.Item == item)));
        Assert.That(window.LaterHeading, Is.EqualTo($"Later ({window.Later.Count})"));
    }

    [Test]
    public void AnAskOnSomeoneElse_IsUnderWaitingOnOthers_AndTheLeadCanBeAskedToChaseIt()
    {
        ProjectViewModel view = _views.Large();
        WaitItemViewModel team = Line(view.WaitsWindow().Others, $"Waiting on {Team}");

        Answer(team, "Ask the lead to chase it").Command.Execute(null);

        Assert.That(_views.Told.Single(), Does.StartWith("large-lead: The owner asks you to chase this"));
    }

    [Test]
    public void WithNoLead_AnAskOnOthers_IsStillListed_WithNothingToPress()
    {
        IReadOnlyList<WaitItemViewModel> others = _views.Large(lead: null).WaitsWindow().Others;

        Assert.That(others, Is.Not.Empty);
        Assert.That(others, Has.All.Property(nameof(WaitItemViewModel.HasButton)).False);
    }

    [Test]
    public void ShowInWaits_FromTheBand_TheOthersLine_AndAHeldPhase_OpensTheWindow()
    {
        ProjectViewModel view = _views.Large();
        List<WaitsViewModel> opened = new List<WaitsViewModel>();
        view.AllWaitsRequested += (_, window) => opened.Add(window);

        view.ShowAllWaitsCommand.Execute(null);
        view.RespondToOthersCommand.Execute(null);
        view.Phases[3].RespondCommand!.Execute(null);

        Assert.That(opened, Has.Count.EqualTo(3));
        Assert.That(opened[0].Title, Is.EqualTo($"Waits: {view.Title}"));
    }

    [Test]
    public void ALaterPhase_HoldsItsWaits_UnderItsHeading()
    {
        ProjectViewModel view = _views.Large();

        Assert.That(view.Phases[0].Held, Is.Empty);
        Assert.That(view.Phases[2].HeldText, Is.EqualTo("When this phase starts, 9 things wait: 7 for you and 2 on others."));
    }

    [TestCase(ProjectViewGrouping.Objectives)]
    [TestCase(ProjectViewGrouping.Flow)]
    public void TheWaitingChip_FiltersToAsManyThingsAsItSays_InEitherLens(ProjectViewGrouping lens)
    {
        _views.Settings.Write(_views.Settings.Read() with
        {
            ProjectGrouping = new Dictionary<string, ProjectViewGrouping>(StringComparer.OrdinalIgnoreCase) { [Large] = lens },
        });
        ProjectViewModel view = _views.Large();
        StateCountViewModel chip = view.Counts.Single(each => each.State == Theseus.Model.Projects.StageNodeState.WaitingOnYou);

        chip.Command!.Execute(null);

        Assert.That(chip.Count, Is.EqualTo(Yours));
        Assert.That(view.NoPieceWaits, Has.Count.EqualTo(chip.Count), "none of these has a piece of work, so all are listed at the top");
    }

    [Test]
    public void ACriterionsLine_SaysWhomEachAskIsOn_AsTheBandDoes()
    {
        ProjectViewModel view = _views.Large();
        IReadOnlyList<CriterionViewModel> criteria = view.Phases[0].Objectives[0].Criteria;

        Assert.That(criteria.Select(criterion => criterion.Waiting), Has.Member($"Waiting for you: {SharedAsk}; Waiting on work: an audit store (1.3)")
            .And.Member($"Waiting on {Team}: an answer"));
    }

    [Test]
    public void AnAskAddedInALaterPhase_ChangesWhatTheViewDraws()
    {
        ProjectViewModel before = _views.Large();
        File.WriteAllText(Path, FileText.Replace("Waiting: work: the routes built\n\n**Pipeline:** feature\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n\n### Objective 6.5",
            "Waiting: work: the routes built; owner: a new ask\n\n**Pipeline:** feature\n| Workstream | Slug | Branch | Repos |\n|---|---|---|---|\n\n### Objective 6.5", StringComparison.Ordinal));
        ProjectViewModel after = _views.Large(previous: before, write: false);

        Assert.That(after.Phases[6].Held.Count, Is.EqualTo(before.Phases[6].Held.Count + 1));
        Assert.That(after.Signature, Is.Not.EqualTo(before.Signature), "a refresh redraws for a held wait");
    }
}
