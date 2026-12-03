using Theseus.App.ViewModels;
using Theseus.Model.Abstractions;
using Theseus.Model.Domain;
using Theseus.Model.Sessions;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The details are a slim panel in tabs. What is going on with a card applies the
/// moment it is changed; how its sessions start is edited in a dialog with its own Save and Cancel. One
/// Save for everything lost a half-made link without a word, because it also closed the drawer.
/// </summary>
[TestFixture]
public class DetailDrawerViewModelTests
{
    private BoardFixture _fixture = null!;
    private DetailDrawerViewModel _drawer = null!;
    private int _saves;

    [SetUp]
    public void SetUp()
    {
        _fixture = new BoardFixture().With("one").With("two");
        _fixture.Board.Refresh();
        _saves = 0;
        _drawer = new DetailDrawerViewModel(_fixture.Plans, new NoRuns(), new NoWorkflows(), card =>
        {
            _fixture.Board.Persist(card);
            _saves++;
        });
    }

    [Test]
    public void Show_OpensOnOverview()
    {
        _drawer.Show(Card("one"));

        Assert.That(_drawer.SelectedTab, Is.EqualTo(DrawerTab.Overview));
    }

    [Test]
    public void InARunningProject_TheDrawerSaysWhoStartsTheCard_AndItsStartReadsStartAnyway()
    {
        // Nigel, 2026-11-23: "Yes, same as the box" for the drawer's own Start.
        _drawer.WhoStarts = key => key == "one" ? new ProjectRunStart("Lead starts it, when the project's plan reaches it.") : null;

        _drawer.Show(Card("one"));
        (string StartLabel, string? StartedBy) running = (_drawer.StartLabel, _drawer.StartedBy);
        _drawer.Show(Card("two"));

        Assert.Multiple(() =>
        {
            Assert.That(running, Is.EqualTo(("Start anyway…", "Lead starts it, when the project's plan reaches it.")));
            Assert.That((_drawer.StartLabel, _drawer.HasStartedBy), Is.EqualTo(("Start", false)), "elsewhere the card's own Start");
        });
    }

    [Test]
    public void StartsWords_FollowTheCard_WhenItsSessionEndsWithoutARefresh()
    {
        // Review of the drawer's Start: its words came only from a board refresh, so an ended session still read "Start".
        WorkstreamCardViewModel card = Card("one");
        card.Lifecycle = SessionLifecycle.Running;
        _drawer.Show(card);
        List<string?> raised = new List<string?>();
        _drawer.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        card.Lifecycle = SessionLifecycle.Ended;

        Assert.Multiple(() =>
        {
            Assert.That(_drawer.StartLabel, Is.EqualTo(card.PrimaryAction));
            Assert.That(raised, Does.Contain(nameof(DetailDrawerViewModel.StartLabel)));
        });
    }

    [Test]
    public void AGreyedArchive_SaysWhyInPlainView()
    {
        Card("one").Lifecycle = SessionLifecycle.Running;
        _drawer.Show(Card("one"));

        Assert.That(_drawer.ArchiveWhyNot, Is.EqualTo("Stop its session first"),
            "git-22, 2026-11-23: the reason was only inside the ⋯ menu");

        Card("one").Lifecycle = SessionLifecycle.Ended;
        _drawer.Show(Card("one"));

        Assert.That(_drawer.ArchiveWhyNot, Is.Empty);
    }

    [Test]
    public void Show_CanOpenOnAnotherTab()
    {
        _drawer.Show(Card("one"), DrawerTab.Links);

        Assert.That(_drawer.SelectedTab, Is.EqualTo(DrawerTab.Links));
    }

    [Test]
    public void Blocked_IsSavedTheMomentItIsTicked()
    {
        _drawer.Show(Card("one"));

        _drawer.IsBlocked = true;

        Assert.That(Card("one").Workstream.IsBlocked, Is.True);
        Assert.That(_saves, Is.EqualTo(1));
        Assert.That(_drawer.IsOpen, Is.True, "nothing on Overview closes the drawer");
    }

    [Test]
    public void ReopenTomorrow_IsSavedTheMomentItIsTicked()
    {
        _drawer.Show(Card("one"));

        _drawer.ReopenTomorrow = false;

        Assert.That(Card("one").Workstream.ReopenTomorrow, Is.False);
    }

    [Test]
    public void Title_IsSavedWhenChanged()
    {
        _drawer.Show(Card("one"));

        _drawer.Title = "Renamed";

        Assert.That(_fixture.Plans.TryRead("one")!.Title, Is.EqualTo("Renamed"));
    }

    [Test]
    public void AJiraKey_IsSavedWhenAdded()
    {
        _drawer.Show(Card("one"));
        _drawer.NewJiraKey = "KITE-1";

        _drawer.AddJiraKeyCommand.Execute(null);

        Assert.That(Card("one").Workstream.JiraKeys, Is.EquivalentTo(new[] { "KITE-1" }));
    }

    [Test]
    public void Showing_SavesNothing()
    {
        _drawer.Show(Card("one"));

        Assert.That(_saves, Is.Zero);
    }

    [Test]
    public void AnOverviewChange_LeavesUnsavedSetupAlone()
    {
        _drawer.Show(Card("one"));
        _drawer.WorkingDirectory = @"C:\elsewhere";

        _drawer.IsBlocked = true;

        Assert.That(_fixture.Plans.TryRead("one")!.Cwd, Is.EqualTo(@"C:\work"));
        Assert.That(_drawer.IsSetupDirty, Is.True);
    }

    [Test]
    public void TheBoardSavingTheSameSetupUnderneath_TellsSaveItHasNothingToSave()
    {
        WorkstreamCardViewModel card = Card("one");
        _drawer.Show(card);
        _drawer.WorkingDirectory = @"C:\elsewhere";
        int raised = 0;
        _drawer.SaveCommand.CanExecuteChanged += (_, _) => raised++;

        card.Workstream = card.Workstream with { WorkingDirectory = @"C:\elsewhere" };

        Assert.Multiple(() =>
        {
            Assert.That(raised, Is.GreaterThan(0), "a Save button bound to it must be told to ask again");
            Assert.That(_drawer.SaveCommand.CanExecute(null), Is.False);
        });
    }

    [Test]
    public void EditingSetup_MarksItUnsaved_AndPuttingItBackDoesNot()
    {
        _drawer.Show(Card("one"));

        _drawer.EveryStartPrompt = "Run the tests.";
        Assert.That(_drawer.IsSetupDirty, Is.True);

        _drawer.EveryStartPrompt = string.Empty;
        Assert.That(_drawer.IsSetupDirty, Is.False);
    }

    [Test]
    public void EditSetup_OpensTheSetupDialog()
    {
        _drawer.Show(Card("one"));

        _drawer.EditSetupCommand.Execute(null);

        Assert.That(_drawer.IsEditingSetup, Is.True);
    }

    [Test]
    public void Save_WritesTheSetupAndClosesOnlyTheDialog()
    {
        _drawer.Show(Card("one"));
        _drawer.EditSetupCommand.Execute(null);
        _drawer.WorkingDirectory = @"C:\elsewhere";
        _drawer.EveryStartPrompt = "Run the tests.";

        _drawer.SaveCommand.Execute(null);

        Assert.That(_fixture.Plans.TryRead("one")!.Cwd, Is.EqualTo(@"C:\elsewhere"));
        Assert.That(Card("one").Workstream.EveryStartPrompt, Is.EqualTo("Run the tests."));
        Assert.That(_drawer.IsSetupDirty, Is.False);
        Assert.That(_drawer.IsEditingSetup, Is.False);
        Assert.That(_drawer.IsOpen, Is.True);
    }

    [Test]
    public void Save_IsOnlyOfferedWhenSomethingChanged()
    {
        _drawer.Show(Card("one"));
        _drawer.EditSetupCommand.Execute(null);

        Assert.That(_drawer.SaveCommand.CanExecute(null), Is.False);

        _drawer.WindowGroup = "research";

        Assert.That(_drawer.SaveCommand.CanExecute(null), Is.True);
    }

    [Test]
    public void Cancel_PutsTheSetupBackAndSavesNothing()
    {
        _drawer.Show(Card("one"));
        _drawer.EditSetupCommand.Execute(null);
        _drawer.WorkingDirectory = @"C:\elsewhere";
        _drawer.NewDirectory = @"C:\extra";
        _drawer.AddDirectoryCommand.Execute(null);

        _drawer.CancelSetupCommand.Execute(null);

        Assert.That(_drawer.WorkingDirectory, Is.EqualTo(@"C:\work"));
        Assert.That(_drawer.AddDirectories, Is.Empty);
        Assert.That(_drawer.IsSetupDirty, Is.False);
        Assert.That(_drawer.IsEditingSetup, Is.False);
        Assert.That(_fixture.Plans.TryRead("one")!.Cwd, Is.EqualTo(@"C:\work"));
        Assert.That(_saves, Is.Zero);
    }

    [Test]
    public void ShowingAnotherCard_ForgetsAnUnsavedSetup()
    {
        _drawer.Show(Card("one"));
        _drawer.EditSetupCommand.Execute(null);
        _drawer.WorkingDirectory = @"C:\elsewhere";

        _drawer.Show(Card("two"));

        Assert.That(_drawer.Key, Is.EqualTo("two"));
        Assert.That(_drawer.IsEditingSetup, Is.False);
        Assert.That(_fixture.Plans.TryRead("one")!.Cwd, Is.EqualTo(@"C:\work"));
    }

    [Test]
    public void Close_WithNothingUnsaved_Closes()
    {
        _drawer.Show(Card("one"));

        _drawer.CloseCommand.Execute(null);

        Assert.That(_drawer.IsOpen, Is.False);
    }

    [Test]
    public void TheTagsField_SavesItsTags_AndATagAddedElsewhereMeanwhileIsKept()
    {
        _drawer.Show(Card("one"));
        _drawer.TagEditor.NewTag = "security";
        _drawer.TagEditor.EnterCommand.Execute(null);

        _fixture.Board.Tags.Set([Card("one")], "bym", on: true);
        _drawer.Reload(Card("one"));
        _drawer.TagEditor.RemoveCommand.Execute("security");

        Assert.Multiple(() =>
        {
            Assert.That(Card("one").Tags, Is.EqualTo(new[] { "bym" }), "the menu's tag is not undone by the drawer (review T1)");
            Assert.That(_drawer.TagEditor.Tags, Is.EqualTo(new[] { "bym" }));
            Assert.That(_fixture.Sidecars.Single(sidecar => sidecar.Key == "one").Tags, Is.EqualTo(new[] { "bym" }));
        });
    }

    [Test]
    public void TheTagsField_KeepsATagAddedElsewhere_EvenBeforeItHearsOfIt()
    {
        _drawer.Show(Card("one"));
        _fixture.Board.Tags.Set([Card("one")], "bym", on: true);

        _drawer.TagEditor.NewTag = "security";
        _drawer.TagEditor.EnterCommand.Execute(null);

        Assert.That(Card("one").Tags, Is.EqualTo(new[] { "bym", "security" }));
    }

    private WorkstreamCardViewModel Card(string key) => _fixture.Card(key)!;

    private sealed class NoRuns : IRunLog
    {
        public void Append(SessionRun run)
        {
        }

        public void AppendEnd(RunEnd end)
        {
        }

        public IReadOnlyList<SessionRun> Read() => [];
    }

    private sealed class NoWorkflows : IWorkflowRunReader
    {
        public IReadOnlyList<WorkflowRun> Read(string? sessionId) => [];
    }
}
