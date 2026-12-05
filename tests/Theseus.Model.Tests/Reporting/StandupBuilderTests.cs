using Theseus.Model.Attention;
using Theseus.Model.Domain;
using Theseus.Model.Links;
using Theseus.Model.Projects;
using Theseus.Model.Reporting;

namespace Theseus.Tests.Reporting;

/// <summary>
/// 1.10, criteria 4 to 18: what the morning standup lists, how it groups it by project and work item, and what each line
/// says. The records are invented, modelled on a real day.
/// </summary>
[TestFixture]
public class StandupBuilderTests
{
    private const string Site = "https://example.atlassian.net";

    private static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    private static readonly StandupDay Span = StandupDay.For(new DateOnly(2026, 11, 27), Now, TimeZoneInfo.Utc);

    private static readonly StandupProjectFacts Bugs = new("bugs", "Fixing Bugs",
        [new StandupObjective("0.3", "Fix ABC-1: the list leaks", 3, 3), new StandupObjective("0.4", "Fix ABC-2", 0, 3)]);

    private static readonly StandupProjectFacts Tool = new("tool", "The Tool", [new StandupObjective("2.4", "Ship it", 5, 8)]);

    [Test]
    public void ACardWithNoRecordInTheSpan_IsNotListed_AndOneWithARecordIs()
    {
        StandupReport report = Build(Records([Card("fix-1", "Fix ABC-1", "bugs", "ABC-1"), Card("idle", "Idle card", "bugs", "ABC-2")])
            with { Work = [Start("fix-1", "ABC-1", 14, 16)] });

        Assert.That(CardsIn(report), Is.EqualTo(new[] { "fix-1" }));
    }

    [Test]
    public void CardsAreGroupedByProject_InBoardOrder_ThenNotInAProject()
    {
        StandupReport report = Build(Records([Card("loose", "Loose card", null), Card("t1", "Tool 2.4", "tool"), Card("fix-1", "Fix ABC-1", "bugs", "ABC-1")])
            with { CardEvents = [Event("loose", 8, "Started by you"), Event("t1", 8, "Started by you"), Event("fix-1", 8, "Started by you")] });

        Assert.That(report.Projects.Select(project => project.Title), Is.EqualTo(new[] { "Fixing Bugs", "The Tool", StandupProject.NoProjectTitle }));
    }

    [Test]
    public void MovementGoesToTheIssueStartWorkNamed_ForItsSpan()
    {
        StandupReport report = Build(Records([Card("fix", "Fix two things", "bugs", "ABC-1", "ABC-2")])
            with { Work = [Start("fix", "ABC-1", 10, 0), Start("fix", "ABC-2", 12, 0), Stop("fix", 13, 0)] });

        IReadOnlyList<StandupItem> items = report.Projects.Single().Items;

        Assert.Multiple(() =>
        {
            Assert.That(items.Select(item => item.Heading.Label), Is.EqualTo(new[] { "ABC-1", "ABC-2" }));
            Assert.That(items[0].Parts.Single().Lines.Single().Text, Is.EqualTo("Worked on from 10:00 to 12:00."));
            Assert.That(items[1].Parts.Single().Lines.Single().Text, Is.EqualTo("Worked on from 12:00 to 13:00."));
        });
    }

    [Test]
    public void MovementOutsideAnySpan_GoesToTheCardsOnlyItem()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")]) with { CardEvents = [Event("fix", 8, "Restarted by the lead: carry on")] });

        StandupItem item = report.Projects.Single().Items.Single();

        Assert.Multiple(() =>
        {
            Assert.That(item.Heading.Label, Is.EqualTo("ABC-1"));
            Assert.That(item.Parts.Single().Lines.Single().Text, Is.EqualTo("Restarted by the lead at 08:00."), "only up to the first colon");
        });
    }

    [Test]
    public void ElseMovementGoesToTheKeyTheCardsTitleNames()
    {
        StandupReport report = Build(Records([Card("verify", "Verify: Fix ABC-2 (Api)", "bugs", "ABC-1", "ABC-2")])
            with { CardEvents = [Event("verify", 8, "Started by you")] });

        Assert.That(report.Projects.Single().Items.Single().Heading.Label, Is.EqualTo("ABC-2"));
    }

    [Test]
    public void OneKeyOnSeveralCards_IsOneItem_WithEachCardsPartNamedByItsRole()
    {
        StandupReport report = Build(Records([Card("fix-ndc", "Fix ABC-1 (Web)", "bugs", "ABC-1"), Card("verify-core", "Verify: Fix ABC-1 (Api)", "bugs", "ABC-1")])
            with { CardEvents = [Event("fix-ndc", 7, "Restarted by the lead"), Event("verify-core", 8, "Started by you")] });

        StandupItem item = report.Projects.Single().Items.Single();

        Assert.That(item.Parts.Select(part => part.Name), Is.EqualTo(new[] { "Fix (Web)", "Verify (Api)" }));
    }

    [Test]
    public void APullRequestWhoseTitleBeginsWithTheKey_IsInsideTheJiraItem()
    {
        StandupReport report = Build(Records([Card("fix", "Fix two", "bugs", "ABC-1", "ABC-2")])
            with { WorkItems = [Pr("fix", "17", "ABC-2 Stop the leak", 15, 36)], Work = [Start("fix", "ABC-2", 15, 0)] });

        IReadOnlyList<StandupItem> items = report.Projects.Single().Items;

        Assert.Multiple(() =>
        {
            Assert.That(items.Select(item => item.Heading.Label), Is.EqualTo(new[] { "ABC-2" }));
            Assert.That(items.Single().Lines.Select(line => line.Text), Has.Some.StartsWith("PR 17, ABC-2 Stop the leak, recorded at 15:36"));
        });
    }

    [Test]
    public void APullRequestOnACardWithOneKey_IsInsideIt()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")]) with { WorkItems = [Pr("fix", "17", "Stop the leak", 15, 36)] });

        Assert.That(report.Projects.Single().Items.Single().Heading.Label, Is.EqualTo("ABC-1"));
    }

    [Test]
    public void APullRequestOnACardWithNoKey_IsAnItemOfItsOwn()
    {
        StandupReport report = Build(Records([Card("t1", "Tool work", "tool")]) with { WorkItems = [Pr("t1", "3", "The kanban", 15, 0)] });

        StandupItem item = report.Projects.Single().Items.Single();

        Assert.Multiple(() =>
        {
            Assert.That(item.Heading.Label, Is.EqualTo("PR 3"));
            Assert.That(item.Heading.Title, Is.EqualTo("The kanban"));
            Assert.That(item.Heading.Url, Is.EqualTo("https://github.com/owner/repo/pull/3"));
        });
    }

    [Test]
    public void ACardWithSeveralItems_AndNothingToChooseBetween_IsNotOnAWorkItem_AndSaysWhatItCarries()
    {
        StandupReport report = Build(Records([Card("lead", "Tool lead", "tool")])
            with
            {
                WorkItems = [Pr("lead", "1", "One", 1, 0, at: Now.AddDays(-5)), Pr("lead", "2", "Two", 1, 0, at: Now.AddDays(-5))],
                CardEvents = [Event("lead", 8, "Started by you")],
            });

        StandupProject project = report.Projects.Single();

        Assert.Multiple(() =>
        {
            Assert.That(project.Items, Is.Empty);
            Assert.That(project.Untracked.Single().Heading.Label, Is.EqualTo("Tool lead"));
            Assert.That(project.Untracked.Single().Lines.Select(line => line.Text), Does.Contain("Carries PR 1 and PR 2."));
        });
    }

    [Test]
    public void NothingThatMoved_IsMissing_AndNothingIsShownTwice()
    {
        StandupCard[] cards = new[]
        {
            Card("fix-ndc", "Fix ABC-1 (Web)", "bugs", "ABC-1"), Card("verify", "Verify: Fix ABC-1 (Api)", "bugs", "ABC-1"),
            Card("two", "Fix two", "bugs", "ABC-1", "ABC-2"), Card("lead", "Bugs lead", "bugs"), Card("loose", "Loose", null),
        };
        StandupReport report = Build(Records(cards)
            with
            {
                CardEvents = [.. cards.Select(card => Event(card.Key, 8, "Started by you"))],
                Work = [Start("two", "ABC-2", 9, 0)],
            });

        List<StandupPart> parts = report.Projects.SelectMany(project => project.Items.Concat(project.Untracked)).SelectMany(item => item.Parts).ToList();
        List<StandupLine> lines = parts.SelectMany(part => part.Lines).Where(line => line.Text.StartsWith("Started", StringComparison.Ordinal)).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(parts.Select(part => part.CardKey).Distinct(), Is.EquivalentTo(cards.Select(card => card.Key)));
            Assert.That(lines, Has.Count.EqualTo(cards.Length), "each card's start shown once");
        });
    }

    [Test]
    public void ItemsAreOrderedByLatestMovement_NewestLast()
    {
        StandupReport report = Build(Records([Card("late", "Late", "bugs", "ABC-1"), Card("early", "Early", "bugs", "ABC-2")])
            with { CardEvents = [Event("late", 20, "Started by you"), Event("early", 7, "Started by you")] });

        Assert.That(report.Projects.Single().Items.Select(item => item.Heading.Label), Is.EqualTo(new[] { "ABC-2", "ABC-1" }));
    }

    [Test]
    public void TheHeading_LinksTheIssue_AndSaysWhenNoTitleIsRecorded()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")]) with { CardEvents = [Event("fix", 8, "Started by you")] });

        StandupHeading heading = report.Projects.Single().Items.Single().Heading;

        Assert.Multiple(() =>
        {
            Assert.That(heading.Title, Is.EqualTo("(no title recorded)"));
            Assert.That(heading.Url, Is.EqualTo($"{Site}/browse/ABC-1"));
        });
    }

    [Test]
    public void TheNowLine_PutsAReportWaitingForTheOwnerFirst()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1") with { Stage = "Fix", State = "stopped" }])
            with { Links = [Reported("fix", "lead", "done", 23, 41)] });

        Assert.That(report.Projects.Single().Items.Single().Now!.Text,
            Is.EqualTo("Now: reported done at 23:41 and waits for your confirmation; at Fix, stopped."));
    }

    [Test]
    public void TheNowLine_GivesTheStage_ThenTheLatestReportAndItsConfirmation()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1") with { Stage = "Lessons", State = "ended" }])
            with { Links = [Reported("fix", "lead", "done", 15, 47) with { SatisfiedUtc = At(19, 26), SatisfiedBy = "owner" }] });

        Assert.That(report.Projects.Single().Items.Single().Now!.Text,
            Is.EqualTo("Now: at Lessons, ended; reported done at 15:47, and you confirmed it at 19:26."));
    }

    [Test]
    public void TheNowLine_ForSeveralCards_NamesEachCardsPart()
    {
        StandupReport report = Build(Records([Card("fix-ndc", "Fix ABC-1 (Web)", "bugs", "ABC-1") with { Stage = "Fix", State = "stopped" },
                Card("verify-core", "Verify: Fix ABC-1 (Api)", "bugs", "ABC-1") with { Stage = "Verify", State = "running" }])
            with { CardEvents = [Event("fix-ndc", 7, "Restarted"), Event("verify-core", 8, "Started")] });

        Assert.That(report.Projects.Single().Items.Single().Now!.Text,
            Is.EqualTo("Now: Fix (Web) at Fix, stopped. Verify (Api) at Verify, running."));
    }

    [Test]
    public void TheObjectiveLine_SaysMet_AndXOfY()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1") with { Objective = Bugs.Objectives[0] }])
            with { CardEvents = [Event("fix", 8, "Started")] });

        Assert.That(report.Projects.Single().Items.Single().Objectives.Single().Text,
            Is.EqualTo("Objective 0.3, Fix ABC-1: the list leaks: met, 3 of 3 criteria."));
    }

    [Test]
    public void DutyRuns_AreCounted_NotListed()
    {
        StandupReport report = Build(Records([Card("triage", "Bug triage", "bugs")])
            with { CardEvents = [Event("triage", 7, "Duty \"Queue\" run 1 finished"), Event("triage", 8, "Duty \"Queue\" run 2 finished")] });

        Assert.That(report.Projects.Single().Untracked.Single().Lines.Select(line => line.Text), Is.EqualTo(new[] { "Duties ran 2 times." }));
    }

    [Test]
    public void APullRequestOnAzureDevOps_SaysItsStateIsNotRead()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")])
            with { WorkItems = [Pr("fix", "23129", "ABC-1: lay it out", 9, 0, url: "https://dev.example.com/org/_git/repo/pullrequest/23129")] });

        Assert.That(report.Projects.Single().Items.Single().Lines.Select(line => line.Text),
            Has.Some.EndsWith("Its state is not read: Theseus reads only GitHub."));
    }

    [Test]
    public void APullRequestOnAPrivateGitHubRepo_SaysItIsNotReadWithoutAToken()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1") with { GitHubNeedsToken = true }])
            with { WorkItems = [Pr("fix", "17", "Stop it", 15, 36)] });

        Assert.That(report.Projects.Single().Items.Single().Lines.Select(line => line.Text),
            Has.Some.EndsWith("Its state is not read: GitHub shows this repository only with a token."));
    }

    [Test]
    public void APullRequestOnGitHub_NotYetRead_SaysSo_AndClaimsNoToken()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")]) with { WorkItems = [Pr("fix", "17", "Stop it", 15, 36)] });

        Assert.That(report.Projects.Single().Items.Single().Lines.Select(line => line.Text),
            Has.Some.EndsWith("Its state is not read: the card has no answer from GitHub for it yet."));
    }

    [Test]
    public void APullRequestsStateAsTheCardShowsIt_IsGiven()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")
                with { PullRequestStates = new Dictionary<string, string> { ["17"] = "open, CI passed" } }])
            with { WorkItems = [Pr("fix", "17", "Stop it", 15, 36)] });

        Assert.That(report.Projects.Single().Items.Single().Lines.Select(line => line.Text), Has.Some.EndsWith("Now open, CI passed."));
    }

    [Test]
    public void NoJiraStatus_IsEverShown()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")]) with { CardEvents = [Event("fix", 8, "Started")] });

        Assert.That(AllLines(report).Select(line => line.Text), Has.None.Contain("In Progress").And.None.Contain("To Do"));
    }

    [Test]
    public void TheJournal_GivesTicksDecisionsAndStages_WithTheirTimes()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")])
            with
            {
                PieceEvents =
                [
                    Piece(14, 25, PieceEventKind.Stage, "fix") with { Stage = "Implement", Detail = "writing the fix" },
                    Piece(15, 45, PieceEventKind.CriterionTicked, "fix") with { Objective = "0.3", Criterion = 1 },
                    Piece(15, 45, PieceEventKind.CriterionTicked, "fix") with { Objective = "0.3", Criterion = 2 },
                    Piece(15, 46, PieceEventKind.CriterionTicked, "fix") with { Objective = "0.3", Criterion = 3 },
                    Piece(15, 50, PieceEventKind.Decision, "fix") with { Text = "Keep one cache per account.", Detail = "Owner" },
                ],
            });

        Assert.That(report.Projects.Single().Items.Single().Parts.Single().Lines.Select(line => line.Text), Is.EqualTo(new[]
        {
            "At Implement from 14:25: writing the fix.",
            "Criteria 1, 2 and 3 of objective 0.3 ticked at 15:46.",
            "Decision recorded at 15:50: Keep one cache per account.",
        }));
    }

    [Test]
    public void BeforeTheJournalStarted_TheReportSaysFromWhen()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")])
            with { PieceEvents = [Piece(20, 0, PieceEventKind.Stage, "fix") with { Stage = "Plan", Detail = "planning" }] });

        Assert.That(report.Notices.Select(notice => notice.Text), Is.EqualTo(new[]
        {
            "Stages and ticks are recorded from Thursday 26 November at 20:00; earlier ones are not shown.",
            "Decisions, rounds, waits and earlier reports are not recorded yet, so none are shown.",
        }));
    }

    [Test]
    public void AJournalOlderThanTheSpan_NeedsNoNotice()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")])
            with
            {
                PieceEvents =
                [
                    Piece(20, 0, PieceEventKind.Stage, "fix") with { At = Now.AddDays(-9), Stage = "Plan", Detail = "planning" },
                    Piece(20, 0, PieceEventKind.Decision, "fix") with { At = Now.AddDays(-8), Text = "One." },
                ],
            });

        Assert.That(report.Notices, Is.Empty);
    }

    [Test]
    public void ANote_ShowsAsTheCardSays_AndALaterNoteReplacesIt()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")])
            with
            {
                PieceEvents =
                [
                    Piece(9, 0, PieceEventKind.StandupNote, "fix") with { Text = "First." },
                    Piece(17, 0, PieceEventKind.StandupNote, "fix") with { Text = "Waits on support's reply." },
                ],
            });

        Assert.That(report.Projects.Single().Items.Single().Lines.Select(line => line.Text), Is.EqualTo(new[] { "A fix says: Waits on support's reply." }));
    }

    [Test]
    public void TheBranch_GivesTheCutCommitsAndMerges()
    {
        IReadOnlyList<BranchReflogEntry> reflog = BranchReflog.Parse(
            "d\tb@{2026-11-26T15:07:00Z}\tmerge origin/develop: Merge made by the 'ort' strategy.\n"
            + "c\tb@{2026-11-26T14:50:00Z}\tcommit: Three\nb\tb@{2026-11-26T14:23:00Z}\tcommit: One\n"
            + "a\tb@{2026-11-26T14:12:00Z}\tbranch: Created from refs/remotes/origin/develop\n");
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")
            with { Branches = [BranchMovement.Of("repo", "owner/fix-abc-1", reflog, Span.From, Span.To)] }]));

        Assert.That(report.Projects.Single().Items.Single().Lines.Single().Text, Is.EqualTo(
            "Branch owner/fix-abc-1: cut from origin/develop at 14:12; 2 commits from 14:23 to 14:50; origin/develop merged in at 15:07."));
    }

    [Test]
    public void OnAMonday_TimesBeforeTheDayNameTheirDay_SoFridayAndMondayAreNotMistakenForOne()
    {
        StandupDay monday = StandupDay.For(new DateOnly(2026, 11, 30), new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc);
        DateTimeOffset friday = new DateTimeOffset(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")])
            with
            {
                Span = monday,
                CardEvents = [new CardEvent(friday, "fix", "Started by you"), new CardEvent(friday.AddDays(3).AddHours(-2), "fix", "Started by you")],
                Work = [new WorkMark("s", "fix", WorkMarkKind.Start, "ABC-1", null, friday), new WorkMark("s", "fix", WorkMarkKind.Stop, null, null, friday.AddHours(1))],
            });

        Assert.That(report.Projects.Single().Items.Single().Lines.Select(line => line.Text), Is.EquivalentTo(new[]
        {
            "Started by you on Friday at 10:00.", "Worked on from Friday 10:00 to Friday 11:00.", "Started by you at 08:00.",
        }));
    }

    [Test]
    public void ASpecAcceptance_InTheJournalAndToldToTheSession_IsShownOnce()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1") with { Slug = "fix" }])
            with
            {
                OwnerEvents = [new OwnerEvent("fix", "Your spec (version abc1234) was accepted: carry on to the plan.", At(22, 43))],
                PieceEvents = [new PieceEvent(At(22, 43), PieceEventKind.SpecAccepted, "bugs", "piece-1", "fix", PieceEvent.Owner)],
            });

        Assert.That(report.Projects.Single().Items.Single().Lines.Select(line => line.Text), Is.EqualTo(new[] { "Spec accepted at 22:43." }));
    }

    [Test]
    public void AnOwnerEvent_ToldToTheSession_ReadsAsTheCardsInTheReport()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")])
            with { OwnerEvents = [new OwnerEvent("fix", "Your spec (version abc1234) was accepted: carry on to the plan.", At(22, 43))] });

        Assert.That(report.Projects.Single().Items.Single().Lines.Single().Text, Is.EqualTo("Its spec (version abc1234) was accepted at 22:43."));
    }

    [Test]
    public void APullRequestWithNoLink_SaysSo_AndNamesNoHost()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")])
            with { WorkItems = [new WorkItem("fix", WorkItemKind.PullRequest, "17", "Stop it", null, At(15, 36))] });

        Assert.That(report.Projects.Single().Items.Single().Lines.Select(line => line.Text),
            Has.Some.EndsWith("Its state is not read: no link is recorded for it."));
    }

    [Test]
    public void AProjectWithNoMovement_StillHasItsSummaryLine()
    {
        StandupReport report = new StandupBuilder().Build(Records([Card("fix", "A fix", "bugs", "ABC-1")], Bugs, Tool) with { CardEvents = [Event("fix", 8, "Started")] });

        Assert.Multiple(() =>
        {
            Assert.That(report.Projects.SelectMany(project => project.Summary).Select(line => line.Text), Has.Some.StartWith("The Tool:"));
            Assert.That(report.Projects.Single(project => project.Name == "tool").Moved, Is.False);
        });
    }

    [Test]
    public void AStartBeforeTheSpan_SaysWhenItReallyBegan()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")])
            with { Work = [Start("fix", "ABC-1", 14, 0) with { At = new DateTimeOffset(2026, 11, 24, 14, 0, 0, TimeSpan.Zero) }, Stop("fix", 21, 7)] });

        Assert.That(report.Projects.Single().Items.Single().Lines.Single().Text, Is.EqualTo("Worked on from Tuesday 24 November 14:00 to 21:07."));
    }

    [Test]
    public void ALineRecordedTwice_IsShownOnce()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")])
            with { CardEvents = [Event("fix", 9, "Handed over, and /exit typed"), Event("fix", 9, "Handed over, and /exit typed")] });

        Assert.That(report.Projects.Single().Items.Single().Lines.Select(line => line.Text), Is.EqualTo(new[] { "Handed over, and /exit typed at 09:00." }));
    }

    [Test]
    public void AMergeOfABareCommit_IsNamedByItsShortHash()
    {
        IReadOnlyList<BranchReflogEntry> reflog = BranchReflog.Parse("d\tb@{2026-11-26T08:12:00Z}\tmerge c0b47ddd3debec47dc695d353124014128c64371: Fast-forward\n");
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")
            with { Branches = [BranchMovement.Of("repo", "owner/fix", reflog, Span.From, Span.To)] }]));

        Assert.That(report.Projects.Single().Items.Single().Lines.Single().Text, Is.EqualTo("Branch owner/fix: commit c0b47ddd fast-forwarded at 08:12."));
    }

    [Test]
    public void ASingleCommit_IsQuoted()
    {
        IReadOnlyList<BranchReflogEntry> reflog = BranchReflog.Parse("b\tb@{2026-11-26T20:13:00Z}\tcommit: Add the test\n");
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")
            with { Branches = [BranchMovement.Of("repo", "owner/fix", reflog, Span.From, Span.To)] }]));

        Assert.That(report.Projects.Single().Items.Single().Lines.Single().Text, Is.EqualTo("Branch owner/fix: 1 commit at 20:13 (\"Add the test\")."));
    }

    [Test]
    public void ReportsAndConfirmations_AreMovement()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1"), Card("lead", "Bugs lead", "bugs")])
            with
            {
                Links = [Reported("fix", "lead", "done", 15, 47) with { SatisfiedUtc = At(19, 26), SatisfiedBy = "owner" }],
                PieceEvents = [Piece(15, 47, PieceEventKind.Reported, "fix") with { Link = "lk-fix", Card = "lead", Verdict = "done", Text = "Fixed." }],
            });

        Assert.That(report.Projects.Single().Items.Single().Parts.Single().Lines.Select(line => line.Text), Is.EqualTo(new[]
        {
            "Reported done to Bugs lead at 15:47.",
            "You confirmed its report to Bugs lead at 19:26.",
        }));
    }

    [Test]
    public void EveryLine_HasASource()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1") with { Stage = "Fix", State = "stopped", Objective = Bugs.Objectives[0] },
                Card("lead", "Bugs lead", "bugs"), Card("loose", "Loose", null)])
            with
            {
                Work = [Start("fix", "ABC-1", 9, 0)],
                CardEvents = [Event("lead", 8, "Started"), Event("loose", 8, "Started"), Event("lead", 9, "Duty \"Q\" run 1 finished")],
                OwnerEvents = [new OwnerEvent("lead", "Your spec (version 1) was accepted: carry on", At(10, 0))],
                Links = [Reported("fix", "lead", "done", 15, 47)],
                WorkItems = [Pr("fix", "17", "Stop it", 15, 36)],
                PieceEvents = [Piece(15, 45, PieceEventKind.CriterionTicked, "fix") with { Objective = "0.3", Criterion = 1 }],
            });

        Assert.Multiple(() =>
        {
            Assert.That(AllLines(report), Is.Not.Empty);
            Assert.That(AllLines(report).Where(line => string.IsNullOrWhiteSpace(line.Source)).Select(line => line.Text), Is.Empty);
            Assert.That(report.Projects.SelectMany(project => project.Items.Concat(project.Untracked))
                .Where(item => string.IsNullOrWhiteSpace(item.Heading.Source)), Is.Empty);
        });
    }

    [Test]
    public void TheSummary_CountsObjectivesAndCriteria_AndThoseInTheSpan()
    {
        StandupReport report = Build(Records([Card("fix", "A fix", "bugs", "ABC-1")])
            with
            {
                PieceEvents =
                [
                    Piece(15, 45, PieceEventKind.CriterionTicked, "fix") with { Objective = "0.3", Criterion = 1 },
                    Piece(15, 46, PieceEventKind.CriterionTicked, "fix") with { Objective = "0.3", Criterion = 3 },
                ],
            });

        Assert.That(report.Projects.Single().Summary.Single().Text,
            Is.EqualTo("Fixing Bugs: 1 of 2 objectives met, 0.3 in this span. 3 of 6 criteria ticked, 2 of them in this span."));
    }

    [Test]
    public void AProjectThatTicksNothing_SaysSo_AndListsThePiecesReportedDone()
    {
        StandupProjectFacts none = new StandupProjectFacts("bugs", "Fixing Bugs", [new StandupObjective("0.4", "Fix ABC-2", 0, 3)]);
        StandupReport report = new StandupBuilder().Build(Records([Card("fix", "Fix ABC-2", "bugs", "ABC-2"), Card("lead", "Bugs lead", "bugs")], none)
            with { Links = [Reported("fix", "lead", "done", 9, 10)] });

        Assert.That(report.Projects.Single().Summary.Single().Text, Is.EqualTo(
            "Fixing Bugs: 0 of 1 objectives met. 0 of 3 criteria ticked. It records progress as stages, not ticks: 1 piece reported done in this span, ABC-2."));
    }

    private static StandupReport Build(StandupRecords records) => new StandupBuilder().Build(records);

    private static StandupRecords Records(IReadOnlyList<StandupCard> cards, params StandupProjectFacts[] projects) =>
        new(Span, TimeZoneInfo.Utc, cards, projects.Length == 0 ? ProjectsOf(cards) : projects) { JiraSite = Site };

    // The projects the cards are in, so a test about one project sees only it; the summary test adds the other itself.
    private static StandupProjectFacts[] ProjectsOf(IReadOnlyList<StandupCard> cards) =>
        [.. new[] { Bugs, Tool }.Where(project => cards.Any(card => card.Project == project.Name))];

    private static StandupCard Card(string key, string title, string? project, params string[] keys) => new(key, title, project, keys);

    private static DateTimeOffset At(int hour, int minute) => new(2026, 11, 26, hour, minute, 0, TimeSpan.Zero);

    private static WorkMark Start(string card, string issue, int hour, int minute) =>
        new($"s-{card}", card, WorkMarkKind.Start, issue, null, At(hour, minute));

    private static WorkMark Stop(string card, int hour, int minute) => new($"s-{card}", card, WorkMarkKind.Stop, null, null, At(hour, minute));

    private static CardEvent Event(string card, int hour, string text) => new(At(hour, 0), card, text);

    private static WorkItem Pr(string card, string number, string title, int hour, int minute, string? url = null, DateTimeOffset? at = null) =>
        new(card, WorkItemKind.PullRequest, number, title, url ?? $"https://github.com/owner/repo/pull/{number}", at ?? At(hour, minute));

    private static Link Reported(string from, string to, string verdict, int hour, int minute) =>
        new($"lk-{from}", LinkKind.ReportsBack, from, to, At(1, 0), Link.MadeOnTheBoard, "REPORT.md",
            LatestReport: new LinkReport(At(hour, minute), "s", "REPORT.md", "Fixed.", verdict));

    private static PieceEvent Piece(int hour, int minute, PieceEventKind kind, string card) =>
        new(At(hour, minute), kind, "bugs", "piece-1", card, card);

    private static IEnumerable<string> CardsIn(StandupReport report) =>
        report.Projects.SelectMany(project => project.Items.Concat(project.Untracked)).SelectMany(item => item.Parts).Select(part => part.CardKey).Distinct();

    private static IEnumerable<StandupLine> AllLines(StandupReport report) =>
        report.Projects.SelectMany(project => project.Items.Concat(project.Untracked).SelectMany(item => item.Lines).Concat(project.Summary))
            .Concat(report.Notices);
}
