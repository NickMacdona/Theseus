using Theseus.Model.Domain;

namespace Theseus.Tests.Domain;

[TestFixture]
public class WorkstreamAssemblerTests
{
    [Test]
    public void Assemble_TakesTitleColourAndPromptFromThePlanBecauseTheSessionJustWroteIt()
    {
        Workstream workstream = Single(Plan(title: "Contact form validation", color: "#C0392B"), sidecar: null);

        Assert.That(workstream.Title, Is.EqualTo("Contact form validation"));
        Assert.That(workstream.ColorHex, Is.EqualTo("#C0392B"));
        Assert.That(workstream.Prompt, Does.Contain("PROJ-101"));
    }

    [Test]
    public void Assemble_TreatsAnExistingColourAsManualSoMuscleMemoryIsNeverReallocated()
    {
        Assert.That(Single(Plan(), sidecar: null).ColorIsManual, Is.True);
    }

    [Test]
    public void Assemble_StartsAWorkstreamWithNoSidecarInNoLaneAtAllAndOpeningTomorrow()
    {
        Workstream workstream = Single(Plan(), sidecar: null);

        Assert.That(workstream.Column, Is.Empty,
            "the lanes are the user's to name, so a card with no lane recorded is placed by the board");
        Assert.That(BoardAxis.Stages.Resolve(workstream.Column, BoardAxis.Stages.Default),
            Is.EqualTo(BoardAxis.Stages.Default[0]));
        Assert.That(workstream.ReopenTomorrow, Is.True);
        Assert.That(workstream.IsArchived, Is.False);
        Assert.That(workstream.IsBlocked, Is.False);
    }

    [Test]
    public void Assemble_TakesBoardStateFromTheSidecarBecauseThePlanFormatHasNoRoomForIt()
    {
        Workstream workstream = Single(Plan(), Sidecar() with
        {
            Column = "Parked",
            IsBlocked = true,
            ReopenTomorrow = false,
            StatusDocumentPath = @"C:\dev\SESSION-STATUS-contact-forms.md",
        });

        Assert.That(workstream.Column, Is.EqualTo("Parked"));
        Assert.That(workstream.IsBlocked, Is.True);
        Assert.That(workstream.ReopenTomorrow, Is.False);
        Assert.That(workstream.StatusDocumentPath, Is.EqualTo(@"C:\dev\SESSION-STATUS-contact-forms.md"));
    }

    [Test]
    public void Assemble_HarvestsEveryJiraKeyFromThePromptWhenTheSidecarHasNone()
    {
        Assert.That(Single(Plan(), sidecar: null).JiraKeys, Is.EqualTo(new[] { "PROJ-101", "API-202" }));
    }

    [Test]
    public void Assemble_ShowsKeysAddedByHandAlongsideTheOnesTheWorkWasStartedFrom()
    {
        Workstream workstream = Single(Plan(), Sidecar() with { JiraKeys = ["PROJ-999"] });

        Assert.That(workstream.JiraKeys, Is.EquivalentTo(new[] { "PROJ-101", "API-202", "PROJ-999" }));
    }

    [Test]
    public void Assemble_ShowsAnIssueTheSessionRecordedInItsOwnPlan()
    {
        Workstream workstream = Single(Plan() with { JiraKeys = ["KITE-742"] }, Sidecar());

        Assert.That(workstream.JiraKeys, Does.Contain("KITE-742"),
            "an issue raised mid-session is in neither the prompt nor the board");
    }

    [Test]
    public void Assemble_LeavesOffAKeyThatWasTakenOffTheCard()
    {
        Workstream workstream = Single(
            Plan() with { JiraKeys = ["KITE-742"] },
            Sidecar() with { RemovedJiraKeys = ["KITE-742"] });

        Assert.That(workstream.JiraKeys, Does.Not.Contain("KITE-742"));
        Assert.That(workstream.RemovedJiraKeys, Is.EqualTo(new[] { "KITE-742" }),
            "the removal has to survive the read that would otherwise re-harvest it");
    }

    [Test]
    public void Assemble_PrefersThePlansResumeIdBecauseThePlanIsWrittenLast()
    {
        Workstream workstream = Single(
            Plan() with { ResumeSessionId = "from-plan" },
            Sidecar() with { LastSessionId = "from-sidecar" });

        Assert.That(workstream.LastSessionId, Is.EqualTo("from-plan"));
    }

    [Test]
    public void Assemble_FallsBackToTheSidecarsSessionWhenThePlanNamesNone()
    {
        Workstream workstream = Single(Plan(), Sidecar() with { LastSessionId = "from-sidecar" });

        Assert.That(workstream.LastSessionId, Is.EqualTo("from-sidecar"));
    }

    [Test]
    public void Assemble_OrdersByThePlansOwnLaunchOrder()
    {
        Dictionary<string, SessionPlan> plans = new Dictionary<string, SessionPlan>
        {
            ["admin-console"] = Plan() with { Order = 4 },
            ["contact-forms"] = Plan() with { Order = 1 },
            ["job-queue"] = Plan() with { Order = 2 },
        };

        WorkstreamSidecar[] sidecars = new[] { Sidecar() with { Key = "contact-forms", Column = "Done" } };

        Assert.That(WorkstreamAssembler.Assemble(plans, sidecars).Select(w => w.Key),
            Is.EqualTo(new[] { "contact-forms", "job-queue", "admin-console" }),
            "lanes are named by the user and carry no order of their own, so the board groups them");
    }

    [Test]
    public void Assemble_MatchesSidecarsToPlansCaseInsensitivelyLikeTheFileSystemDoes()
    {
        Workstream workstream = Single(Plan(), Sidecar() with { Key = "CONTACT-FORMS", Column = "Done" });

        Assert.That(workstream.Column, Is.EqualTo("Done"));
    }

    [Test]
    public void Assemble_IgnoresASidecarWhosePlanHasBeenDeleted()
    {
        IReadOnlyList<Workstream> workstreams = WorkstreamAssembler.Assemble(
            new Dictionary<string, SessionPlan>(),
            [Sidecar() with { Key = "deleted-workstream" }]);

        Assert.That(workstreams, Is.Empty);
    }

    [Test]
    public void ParseWrittenAt_ReadsTheFormatTheSessionsActuallyWrite()
    {
        DateTimeOffset written = WorkstreamAssembler.ParseWrittenAt("2026-08-25T21:20:33");

        Assert.That(written.Year, Is.EqualTo(2026));
        Assert.That(written.Hour, Is.EqualTo(21));
        Assert.That(written.Minute, Is.EqualTo(20));
    }

    [Test]
    public void ParseWrittenAt_SortsAnUnreadableTimestampToTheStartRatherThanThrowing()
    {
        Assert.That(WorkstreamAssembler.ParseWrittenAt("sometime yesterday"),
            Is.EqualTo(DateTimeOffset.MinValue));
    }

    private static Workstream Single(SessionPlan plan, WorkstreamSidecar? sidecar) =>
        WorkstreamAssembler.Assemble(
            new Dictionary<string, SessionPlan> { ["contact-forms"] = plan },
            sidecar is null ? [] : [sidecar]).Single();

    private static SessionPlan Plan(string title = "Contact form validation", string color = "#C0392B") =>
        new(1, title, color, @"C:\work\repo", [@"C:\work\repo\features\contact-forms"], null,
            "2026-08-25T21:20:33", "Pick up the LEDGER work (PROJ-101 / API-202). PROJ-101 again.");

    private static WorkstreamSidecar Sidecar() =>
        new("contact-forms", "Today", IsBlocked: false, IsArchived: false, ColorIsManual: true,
            ReopenTomorrow: true, [], null, null,
            new DateTimeOffset(2026, 8, 26, 9, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 8, 26, 9, 0, 0, TimeSpan.Zero));
}
