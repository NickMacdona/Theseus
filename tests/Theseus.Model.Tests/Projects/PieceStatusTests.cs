using Theseus.Model.Domain;
using Theseus.Model.Projects;
using Theseus.Model.Questions;
using static Theseus.Tests.Projects.ProjectViewFixtures;

namespace Theseus.Tests.Projects;

/// <summary>
/// A piece of work's state line, who acts next and its action, the first that applies (1.1f F31, replacing 1.1d AC 7),
/// checked word for word.
/// </summary>
[TestFixture]
public class PieceStatusTests
{
    private TestProjectsFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = TestProjectsFolder.Create();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    private static PieceStatus StatusOf(IEnumerable<PieceOfWork> pieces, string name) => pieces.Single(piece => piece.Name == name).Status;

    [TestCase("project-view", "Waiting for you: accept the spec.")]
    [TestCase("readme-runtime", "Next: Review.")]
    [TestCase("resumed-stop", "Done, before method-v0.2.")]
    [TestCase("method-kit", "Done, before method-v0.2.")]
    public void OnTheTheseusFixture(string piece, string text)
    {
        Assert.That(StatusOf(TheseusPieces(_folder), piece).Text, Is.EqualTo(text));
    }

    [TestCase("bym-mcp-identity", "Built; its independent check has not run yet.")]
    [TestCase(RedirectAnchoring, "Not started; it is not listed in project.md.")]
    [TestCase("bym-mcp-preconditions", "Reported back; you confirmed it.")]
    [TestCase(ServerSpec, "Done: handed on to 7 pieces of work.")]
    public void OnTheBuildYourMarketFixture(string piece, string text)
    {
        Assert.That(StatusOf(BuildYourMarketPieces(_folder), piece).Text, Is.EqualTo(text));
    }

    [Test]
    public void TheStatesFollowTheSentences()
    {
        IReadOnlyList<PieceOfWork> pieces = TheseusPieces(_folder);

        Assert.That(StatusOf(pieces, "project-view").State, Is.EqualTo(StageNodeState.WaitingOnYou));
        Assert.That(StatusOf(pieces, "readme-runtime").State, Is.EqualTo(StageNodeState.ToDo));
        Assert.That(StatusOf(pieces, "resumed-stop").State, Is.EqualTo(StageNodeState.Done));
        Assert.That(StatusOf(pieces, "project-view").Mark, Is.EqualTo("◆"));
    }

    [Test]
    public void EveryStatus_HasItsMeaning_FromItsState()
    {
        PieceStatus status = StatusOf(TheseusPieces(_folder), "project-view");

        Assert.That(status.Meaning, Is.EqualTo(StageNodeStates.Meaning(StageNodeState.WaitingOnYou)));
        Assert.That(status.Word, Is.EqualTo("Waiting for you"));
    }

    [Test]
    public void AGate_WaitsForYou_AndOffersAccept()
    {
        PieceStatus status = StatusOf(TheseusPieces(_folder), "project-view");

        Assert.That(status.WhoActs, Is.EqualTo("You; nothing moves until you do."));
        Assert.That(status.Action, Is.EqualTo(PieceAction.Accept));
        Assert.That(status.WaitsForYou, Is.True);
    }

    [Test]
    public void ABugsRule_IsAcceptedAsARule()
    {
        PieceOfWork piece = OnePiece(_folder, "bug", new Dictionary<string, string>
        {
            ["reproduction.md"] = "# Reproduction\n",
            ["fix.md"] = "# Fix\n\n## Spec\nThe rule.\n",
        });

        Assert.That(piece.Status.Text, Is.EqualTo("Waiting for you: accept the rule."));
    }

    [Test]
    public void AChangedSpec_IsAcceptedAgain()
    {
        ProjectFileReading reading = WriteOne(_folder, "feature", Files("spec.md"));
        SpecAcceptance stale = new SpecAcceptance(OneProject, APiece, "an-older-hash", DateTimeOffset.UnixEpoch);

        Assert.That(PiecesOfWork.Build(reading, _ => stale, [Card(ACard)], []).Single().Status.Text,
            Is.EqualTo("Waiting for you: accept the spec again."));
    }

    [Test]
    public void ASessionAsking_WaitsForYou_ToAnswerIt()
    {
        PieceOfWork piece = OnePiece(_folder, "feature", Files("spec.md"), Card(Git22, SessionLifecycle.NeedsAttention) with { Key = ACard },
            accepted: true);

        Assert.That(piece.Status.Text, Is.EqualTo("Waiting for you: git-22 has asked you something in its terminal."));
        Assert.That(piece.Status.WhoActs, Is.EqualTo("You; it does nothing until you answer."));
        Assert.That(piece.Status.Action, Is.EqualTo(PieceAction.Answer));
        Assert.That(piece.Status.WaitsForYou, Is.True);
    }

    [Test]
    public void ASessionAskingAQuestionItRecorded_QuotesIt()
    {
        OwnerQuestion question = new Theseus.Model.Questions.OwnerQuestion("s", "Push the branch now?", IsGuess: false, DateTimeOffset.UnixEpoch);
        PieceOfWork piece = OnePiece(_folder, "feature", Files("spec.md"),
            Card(Git22, SessionLifecycle.NeedsAttention) with { Key = ACard, Question = question }, accepted: true);

        Assert.That(piece.Status.Text, Is.EqualTo("Waiting for you: git-22 asks: Push the branch now?"));
        Assert.That(piece.Status.WhoActs, Is.EqualTo("You; it does nothing until you answer it, here or in its tab."));
        Assert.That(piece.Status.Question, Is.SameAs(question));
        Assert.That(piece.Status.Action, Is.EqualTo(PieceAction.Answer));
    }

    [Test]
    public void AStoppedSessionsAskedQuestion_StillWaitsForYou()
    {
        OwnerQuestion question = new Theseus.Model.Questions.OwnerQuestion("s", "Push the branch now?", IsGuess: false, DateTimeOffset.UnixEpoch);
        PieceOfWork piece = OnePiece(_folder, "feature", Files("spec.md"),
            Card(Git22, SessionLifecycle.Ended) with { Key = ACard, Question = question }, accepted: true);

        Assert.That((piece.Status.Action, piece.Status.WaitsForYou), Is.EqualTo((PieceAction.Answer, true)));
    }

    [Test]
    public void AStoppedSessionsGuess_DoesNotWaitForYou()
    {
        OwnerQuestion question = new Theseus.Model.Questions.OwnerQuestion("s", "Shall I?", IsGuess: true, DateTimeOffset.UnixEpoch);
        PieceOfWork piece = OnePiece(_folder, "feature", Files("spec.md"),
            Card(Git22, SessionLifecycle.Ended) with { Key = ACard, Question = question }, accepted: true);

        Assert.That(piece.Status.Action, Is.Not.EqualTo(PieceAction.Answer));
    }

    [Test]
    public void ASessionStoppedAtAPrompt_SaysWhatItAsks_BeforeAnyQuestion()
    {
        OwnerQuestion question = new Theseus.Model.Questions.OwnerQuestion("s", "Push the branch now?", IsGuess: false, DateTimeOffset.UnixEpoch);
        PermissionPrompt prompt = new Theseus.Model.Questions.PermissionPrompt("s", "Claude needs your permission to use Bash", DateTimeOffset.UnixEpoch.AddMinutes(1));
        PieceOfWork piece = OnePiece(_folder, "feature", Files("spec.md"),
            Card(Git22, SessionLifecycle.NeedsAttention) with { Key = ACard, Question = question, Prompt = prompt }, accepted: true);

        Assert.That(piece.Status.Text, Is.EqualTo("Waiting for you: git-22 needs your permission to use Bash"));
        Assert.That(piece.Status.Action, Is.EqualTo(PieceAction.Answer));
        Assert.That(piece.Status.WaitsForYou, Is.True);
    }

    [Test]
    public void ASessionProbablyAsking_SaysItIsAGuess()
    {
        OwnerQuestion question = new Theseus.Model.Questions.OwnerQuestion("s", "Shall I push?", IsGuess: true, DateTimeOffset.UnixEpoch);
        PieceOfWork piece = OnePiece(_folder, "feature", Files("spec.md"),
            Card(Git22, SessionLifecycle.NeedsAttention) with { Key = ACard, Question = question }, accepted: true);

        Assert.That(piece.Status.Text, Is.EqualTo("Waiting for you: git-22 is probably asking you something: Shall I push?"));
        Assert.That(piece.Status.WaitsForYou, Is.True);
    }

    [Test]
    public void FailedEvidence_IsStuckAtVerify_AndOffersTheEvidence()
    {
        Dictionary<string, string> records = Files("spec.md");
        records["evidence.md"] = FailedEvidence;
        PieceStatus status = OnePiece(_folder, "feature", records, accepted: true).Status;

        Assert.That(status.Text, Is.EqualTo("Stuck at Verify: its evidence failed."));
        Assert.That(status.WhoActs, Is.EqualTo("a-card; nothing for you unless it asks."));
        Assert.That(status.Action, Is.EqualTo(PieceAction.OpenEvidence));
        Assert.That(status.WaitsForYou, Is.False);
    }

    [Test]
    public void MissingEvidence_IsSaidAsItIs_NotStuck_NorNext()
    {
        PieceStatus status = OnePiece(_folder, "feature", Files("spec.md", "review.md"), accepted: true).Status;

        Assert.That((status.State, status.Text, status.WhoActs), Is.EqualTo((StageNodeState.ToDo,
            $"Evidence missing at Verify: {PiecesOfWork.NoEvidenceYet}; nobody is working on it.", "a-card, once you start it.")),
            "with no session, nobody is said to write it (review of PR 5, finding 13)");
    }

    [Test]
    public void ASpecWaitingForYou_IsSaidBeforeMissingEvidence()
    {
        PieceStatus status = OnePiece(_folder, "feature", Files("spec.md", "review.md")).Status;

        Assert.That((status.State, status.WaitsForYou), Is.EqualTo((StageNodeState.WaitingOnYou, true)), "review of PR 5, finding 1");
    }

    [Test]
    public void AFeatureWithNoSpecMd_NeverReadsDone_NorSkipsItsGateUnsaid()
    {
        PieceStatus finished = OnePiece(_folder, "feature", Files("plan.md", "evidence.md", "review.md", "lessons.md"), accepted: true).Status;
        PieceStatus next = OnePiece(_folder, "feature", Files("plan.md", "evidence.md", "review.md"), accepted: true).Status;

        Assert.That(finished.State, Is.Not.EqualTo(StageNodeState.Done));
        Assert.That(finished.Text, Does.Contain("spec gate is not passed here"));
        Assert.That(next.Text, Does.Contain("spec gate is not passed here"), "review of PR 5, finding 12");
    }

    [Test]
    public void ABlockedCard_IsStuck_AndWaitsForYou()
    {
        PieceOfWork piece = OnePiece(_folder, "feature", Files("spec.md"), Card(Git22, blocked: true) with { Key = ACard }, accepted: true);

        Assert.That(piece.Status.Text, Is.EqualTo("Stuck: git-22 is blocked."));
        Assert.That(piece.Status.WhoActs, Is.EqualTo("You: it is marked blocked."));
        Assert.That(piece.Status.WaitsForYou, Is.True);
    }

    [Test]
    public void AWorkingSession_IsBusyOnWhatItSaid()
    {
        PieceOfWork piece = OnePiece(_folder, "feature", Files("research.md", "spec.md", "plan.md"),
            Card(Git22, SessionLifecycle.Running) with { Key = ACard }, accepted: true,
            reports: Said(ACard, PipelineStage.Implement, "writing the reader"));

        Assert.That(piece.Status.Text, Is.EqualTo("Busy: writing the reader."));
        Assert.That(piece.Status.WhoActs, Is.EqualTo("git-22; no action needed."));
        Assert.That(piece.Status.Action, Is.EqualTo(PieceAction.Focus));
    }

    [Test]
    public void AWorkingSession_ThatHasNotSaid_IsBusyButHasNotSaidOnWhat()
    {
        PieceOfWork piece = OnePiece(_folder, "feature", Files("research.md", "spec.md", "plan.md"),
            Card(Git22, SessionLifecycle.Running) with { Key = ACard }, accepted: true);

        Assert.That(piece.Status.Text, Is.EqualTo("Busy, but has not said on what."));
        Assert.That(piece.Stages, Has.None.Matches<StageNode>(stage => stage.State == StageNodeState.Busy));
    }

    [Test]
    public void ABuildBusyAheadOfItsSpec_SaysSo_AndWaitsForYourAcceptance()
    {
        PieceOfWork current = TheseusPieces(_folder, SessionLifecycle.Running).Single(piece => piece.Name == "projects-and-method-ui");

        Assert.That(current.Status.Text, Is.EqualTo("Busy building, ahead of your acceptance of its spec (at its own risk)."));
        Assert.That(current.Status.Action, Is.EqualTo(PieceAction.Accept));
        Assert.That(current.Status.WaitsForYou, Is.True);
    }

    [Test]
    public void BuiltNotChecked_IsCheckedByTheseus_WaitsForNobody_AndOffersCheckItNow()
    {
        PieceStatus status = StatusOf(BuildYourMarketPieces(_folder), "bym-mcp-identity");

        Assert.That(status.WhoActs, Is.EqualTo("Theseus checks it once a scenario names it; if it cannot, Waits for you says why."));
        Assert.That(status.Action, Is.EqualTo(PieceAction.CheckNow),
            "Nigel, 2026-11-28: \"how do I force the check to happen\": the folded box and the kanban card offer Check it now");
        Assert.That(status.WaitsForYou, Is.False, "git-22, 2026-11-23: nothing Theseus makes waits on the owner's press");
        Assert.That(status.Meaning, Does.Contain("Theseus starts it by itself once a test case names the work"));
        Assert.That(status.Meaning, Does.Not.Contain("Only you start one"), "no longer true");
    }

    [Test]
    public void BuiltNotChecked_WithItsSessionBusyAndSilent_SaysToCheckAfterItStops()
    {
        List<PieceCard> cards = BuildYourMarketBoard().Select(card =>
            card.Key == "bym-mcp-w4-mcp-host-and-staff-plugin" ? card with { Lifecycle = SessionLifecycle.Running } : card).ToList();
        PieceOfWork host = BuildYourMarketPieces(_folder, cards).Single(piece => piece.Name == "bym-mcp-host");

        Assert.That(host.Stages[4].State, Is.EqualTo(StageNodeState.HoldoutsNotRun));
        Assert.That(host.Status.WhoActs, Is.EqualTo(
            "Theseus checks it once its session stops."), "git-22, 2026-11-23: Theseus runs the check itself");
    }

    [Test]
    public void AnAnsweredPiece_SaysTheParentSessionTicksItsCriteria()
    {
        PieceStatus status = StatusOf(BuildYourMarketPieces(_folder), "bym-mcp-preconditions");

        Assert.That(status.State, Is.EqualTo(StageNodeState.Answered));
        Assert.That(status.WhoActs, Is.EqualTo(
            "The Specify the BuildYourMarket MCP server session ticks objective 1.1's criteria; nothing for you."));
        Assert.That(status.WaitsForYou, Is.False);
    }

    [Test]
    public void APieceNotInTheProject_IsForYouToAddToAnObjective()
    {
        PieceStatus status = StatusOf(BuildYourMarketPieces(_folder), RedirectAnchoring);

        Assert.That(status.State, Is.EqualTo(StageNodeState.NotInProject));
        Assert.That(status.WhoActs, Is.EqualTo("Nobody yet. Add it to an objective, or start it."));
        Assert.That(status.Action, Is.EqualTo(PieceAction.AddToObjective));
    }

    [Test]
    public void EveryStageToDo_IsNotStarted_AndStartable()
    {
        PieceStatus status = OnePiece(_folder, "feature").Status;

        Assert.That(status.State, Is.EqualTo(StageNodeState.ToDo));
        Assert.That(status.Text, Is.EqualTo("Not started: no records yet."));
        Assert.That(status.WhoActs, Is.EqualTo("a-card, once you start it."));
        Assert.That(status.Action, Is.EqualTo(PieceAction.Start));
    }

    [Test]
    public void FreeformWithNoRecords_IsNotStarted()
    {
        Assert.That(OnePiece(_folder, "freeform").Status.Text, Is.EqualTo("Not started: no records yet."));
    }

    [Test]
    public void OtherwiseItNamesTheNextStage_AfterTheLastDoneOne()
    {
        Assert.That(OnePiece(_folder, "feature", Files("research.md", "spec.md", "plan.md"), accepted: true).Status.Text,
            Is.EqualTo("Next: Implement."));
    }

    [Test]
    public void ADonePiece_NeedsNothing_AndOpensItsRecords()
    {
        PieceStatus status = StatusOf(TheseusPieces(_folder), "stop-timing");

        Assert.That(status.State, Is.EqualTo(StageNodeState.Done));
        Assert.That(status.WhoActs, Is.EqualTo("No action needed."));
        Assert.That(status.Action, Is.EqualTo(PieceAction.OpenRecords));
    }
}
