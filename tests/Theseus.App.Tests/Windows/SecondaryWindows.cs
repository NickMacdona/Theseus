using System.IO;
using System.Windows;
using Theseus.App;
using Theseus.App.Services;
using Theseus.App.ViewModels;
using Theseus.Model.Layout;
using Theseus.Model.Projects;
using Theseus.Model.Proposals;
using Theseus.Model.Reporting;
using Theseus.Model.Reporting.Time;
using Theseus.Model.Waits;
using Theseus.ViewModels.Primitives;

namespace Theseus.Tests.Windows;

/// <summary>
/// The secondary windows of Windows conventions batch WB5, each built over a small model of its own, so a test (or an
/// off-screen capture) can open every one of them without the board behind it. Nothing here reads the real data folder.
/// </summary>
public static class SecondaryWindows
{
    /// <summary>The name each window is known by in a test's message, with the function that builds it.</summary>
    public static IReadOnlyList<(string Name, Func<Window> Build)> All(string scratchFolder) =>
    [
        ("About", () => new AboutWindow()),
        ("AnswerQuestion", () => new AnswerQuestionWindow(AnswerQuestion())),
        ("AddObjective", () => new AddObjectiveWindow()),
        ("AddToProject", () => new AddToProjectWindow([new ProjectOption("theseus", "Theseus", [("1.9", "Windows conventions")])], "wg-secondary-windows")),
        ("Arrange", () => new ArrangeWindow { DataContext = Arrange() }),
        ("Checklist", () => new ChecklistWindow(Checklist())),
        ("DayReport", () => new DayReportWindow()),
        ("FirstRun", () => new FirstRunWindow { DataContext = FirstRun(scratchFolder) }),
        ("Instructions", () => new InstructionsWindow()),
        ("Method", () => new Theseus.App.Method.MethodWindow(new MethodWindowModel().Model)),
        ("NewProject", () => new NewProjectWindow("my-project", "My project")),
        ("NewWorkstream", () => new NewWorkstreamWindow()),
        ("PromptEdit", () => new PromptEditWindow("Identity prompt", "What a session is told about itself when it starts.", "You are {title}.")),
        ("Proposal", () => new ProposalWindow(Proposal())),
        ("Records", () => new RecordsWindow(Records())),
        ("Spec", () => new SpecWindow(Spec(scratchFolder))),
        ("Time", () => new TimeWindow { DataContext = Time() }),
        ("Standup", () => new StandupWindow { DataContext = Standup() }),
        ("Waits", () => new WaitsWindow(Waits())),
    ];

    /// <summary>A standup of one invented project with one item, built at once, nothing written anywhere.</summary>
    public static StandupViewModel Standup()
    {
        DateTimeOffset now = new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
        StandupReport report = new Theseus.Model.Reporting.StandupReport(Theseus.Model.Reporting.StandupDay.For(new DateOnly(2026, 11, 27), now, TimeZoneInfo.Utc),
            TimeZoneInfo.Utc,
            [
                new Theseus.Model.Reporting.StandupProject("bugs", "Fixing Bugs",
                [
                    new Theseus.Model.Reporting.StandupItem(
                        new Theseus.Model.Reporting.StandupHeading("ABC-1", "The list leaks", "https://example.atlassian.net/browse/ABC-1", "work-items.json"),
                        new Theseus.Model.Reporting.StandupLine("Now: at Fix, stopped.", "board"), [],
                        [new Theseus.Model.Reporting.StandupPart("fix", null, [new Theseus.Model.Reporting.StandupLine("Worked on from 14:16 to 15:47.", "work.jsonl")])],
                        now),
                ], [], [new Theseus.Model.Reporting.StandupLine("Fixing Bugs: 1 of 2 objectives met.", "project.md")]),
            ], []);
        StandupViewModel model = new StandupViewModel(_ => () => report, new StandupActions(_ => { }, _ => null, (_, _) => { }, _ => { }, _ => { }), () => now,
            TimeZoneInfo.Utc);
        // Loaded away from the window's thread, whose dispatcher would wait on itself, and before the window binds to it.
        Task.Run(() => model.LoadAsync(new DateOnly(2026, 11, 27))).GetAwaiter().GetResult();

        return model;
    }

    /// <summary>A verifier's question asked with ask_owner, with its options and why, for a session that has a tab.</summary>
    public static AnswerQuestionViewModel AnswerQuestion() =>
        new("Verify: Auth", new Theseus.Model.Questions.OwnerQuestion("s", "Which route for the host scenarios?", IsGuess: false, DateTimeOffset.UnixEpoch)
        {
            Options = ["A: allow a scratch harness", "B: I sign in", "C: record both as not run"],
            Why = "Neither runs without a harness file or your sign-in.",
        }, hasTab: true, "Your answer is typed into its tab as its next turn.");

    /// <summary>A criterion's ask with options, a session's question, an ask held for later, and one on another team.</summary>
    public static WaitsViewModel Waits()
    {
        WaitItem ask = new WaitItem(WaitKind.Decide, "Who reviews it? (objective 0.1).", [])
        {
            Ask = "Who reviews it?",
            Question = "Who reviews it?",
            Options = ["Ana", "Ben"],
            Holds = "objective 0.1, Cache",
            NextPhase = 2,
        };
        WaitItem question = new WaitItem(WaitKind.Answer, "Auth research asks which cache to use.", [])
        {
            Subject = "Auth research",
            Question = "Which cache should it use?",
            Options = ["Redis", "In memory"],
        };
        WaitItem later = ask with { Question = "When should the port start?", Options = ["Now"], LaterPhase = 5 };
        WaitItem others = new WaitItem(WaitKind.Outside, "x", []) { Who = "the gateway team", Ask = "Do the answers stand?", Question = "Do the answers stand?" };

        return new WaitsViewModel("Cache spike", [Line(ask), Line(question)], [Line(later)], [Line(others)]);
    }

    private static WaitItemViewModel Line(WaitItem item)
    {
        WaitQuestion question = Theseus.Model.Projects.WaitQuestions.For(item)!;

        return new WaitItemViewModel(item, question,
            [.. question.Answers.Select(answer => new WaitAnswerViewModel(answer.Label, answer.Then, new Command(_ => { })))]);
    }

    /// <summary>The first-run setup over a scratch Claude Code folder, open on its folder step, with nothing read from this machine.</summary>
    public static FirstRunViewModel FirstRun(string folder)
    {
        Directory.CreateDirectory(folder);
        FirstRunViewModel setup = new(new Theseus.Tests.ViewModels.MemorySettingsStore(),
            new Theseus.Model.Setup.StopHookRegistration(folder, @"C:\Program Files\Theseus\Theseus.Hook.exe"),
            [new GuardViewModel(new Theseus.Model.Guards.GuardInstallation(Theseus.Model.Guards.GuardCatalog.Holdout, folder, folder))],
            () => [new("Claude Code", true, "Claude Code 2.1.300"), new("Node", false, "Node was not found on the PATH")], () => { });
        setup.Open();

        return setup;
    }

    /// <summary>The arranger with one terminal window, read from nowhere: no real window is looked at or moved.</summary>
    public static ArrangeViewModel Arrange()
    {
        ArrangeViewModel model = new();
        model.Groups.Add(new ArrangeGroupViewModel(new TerminalWindow(0, new LayoutRect(0, 0, 1200, 800), false, ["Cache spike", "Auth research"])));

        return model;
    }

    /// <summary>A two-row clear-up list, both rows ticked.</summary>
    public static ChecklistViewModel Checklist() =>
        new(new Checklist("Clear up", "These cards are done. Untick any you want to keep on the board.", "Stop and archive",
            [new ChecklistRow("a", "Auth research", "Done 2 days ago.", "Its session is still open."), new ChecklistRow("b", "Cache spike", "Done today.")],
            ticked => $"{ticked.Count} cards will be stopped and archived."));

    /// <summary>A pending proposal with a short brief.</summary>
    public static ProposalWindowViewModel Proposal() =>
        new(new WorkstreamProposal("pr-1", ProposalStatus.Pending, "auth-research", "s",
                new ProposalRequest("Cache spike", "brief.md", true, null, "A verdict.", [], null), [], DateTimeOffset.UnixEpoch),
            "Auth research", "# Brief\n\nFind out whether the cache helps.\n", _ => null, _ => null, (_, _) => null);

    /// <summary>
    /// The Time window over a small day: two cards of one project and an ad hoc one, a Jira issue, a ledger run with its
    /// cost, built and ready to show.
    /// </summary>
    public static TimeViewModel Time()
    {
        IReadOnlyList<TimeFact> facts = Reporting.Time.TimeFixtures.Facts(
            [
                Reporting.Time.TimeFixtures.Machine("cache", Reporting.Time.TimeFixtures.At(9), Reporting.Time.TimeFixtures.At(12, 30)),
                Reporting.Time.TimeFixtures.Machine("auth", Reporting.Time.TimeFixtures.At(10), Reporting.Time.TimeFixtures.At(11, 15), session: "s2"),
                Reporting.Time.TimeFixtures.Machine("tidy", Reporting.Time.TimeFixtures.At(13), Reporting.Time.TimeFixtures.At(14), session: "s3", project: null),
                Reporting.Time.TimeFixtures.Attended("cache", Reporting.Time.TimeFixtures.At(9), Reporting.Time.TimeFixtures.At(9, 40)),
            ],
            [Reporting.Time.TimeFixtures.Start("cache", "KITE-1", Reporting.Time.TimeFixtures.At(9)), Reporting.Time.TimeFixtures.Stop("cache", Reporting.Time.TimeFixtures.At(12))]);
        TimeData data = Reporting.Time.TimeFixtures.Data(facts, [Reporting.Time.TimeFixtures.Run("cache", "Cache spike", Reporting.Time.TimeFixtures.At(9), Reporting.Time.TimeFixtures.At(12, 30), 0.42m)]);
        TimeViewModel model = new(_ => data, () => Reporting.Time.TimeFixtures.Day);
        model.Refresh();

        return model;
    }

    /// <summary>One written record.</summary>
    public static RecordsViewModel Records() =>
        new("Cache spike: records", new RecordEntry("Plan", "How the work is split", StageNodeState.Done, "plan.md") { StateText = "Written" }, _ => { });

    /// <summary>A spec in <paramref name="folder"/>, which must exist: the window watches it for changes.</summary>
    public static SpecWindowViewModel Spec(string folder)
    {
        const string Text = "# Spec\n\nThe cache is read before the store.\n";
        File.WriteAllText(Path.Combine(folder, "spec.md"), Text);
        SpecAtGate spec = new("theseus", "cache-spike", SpecIdentity.Hash(Text), Text, new WorkstreamSource(folder));

        return new SpecWindowViewModel(spec, shown => shown.ReadAgain(), _ => null, _ => true, _ => { }, (_, _) => "Its card is told.");
    }
}
