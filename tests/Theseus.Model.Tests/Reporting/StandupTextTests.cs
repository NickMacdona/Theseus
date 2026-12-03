using Theseus.Model.Reporting;

namespace Theseus.Tests.Reporting;

/// <summary>
/// 1.10, criteria 19 and 20: the copied text reads aloud and pastes cleanly (no Markdown, URLs written out, one item per
/// paragraph), and the export is Markdown with linked headings. Both come from the one report model.
/// </summary>
[TestFixture]
public class StandupTextTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    private static readonly StandupDay Span = StandupDay.For(new DateOnly(2026, 11, 27), Now, TimeZoneInfo.Utc);

    private static readonly StandupReport Report = new(Span, TimeZoneInfo.Utc,
    [
        new StandupProject("bugs", "Fixing Bugs",
        [
            new StandupItem(new StandupHeading("ABC-1", "[Support] The list leaks", "https://example.atlassian.net/browse/ABC-1", "s"),
                new StandupLine("Now: at Fix, stopped.", "s"),
                [new StandupLine("Objective 0.3, Fix ABC-1: met, 3 of 3 criteria.", "s")],
                [
                    new StandupPart("fix", "Fix (Web)", [new StandupLine("Worked on from 14:16 to 15:47.", "s")]),
                    new StandupPart("verify", "Verify (Api)", [new StandupLine("Reported go to Bugs lead at 09:06.", "s")]),
                ],
                Now),
        ],
        [
            new StandupItem(new StandupHeading("Bug triage", null, null, "s"), null, [],
                [new StandupPart("triage", null, [new StandupLine("Duties ran 57 times.", "s")])], Now),
        ],
        [new StandupLine("Fixing Bugs: 1 of 2 objectives met. 3 of 6 criteria ticked.", "s")]),
        new StandupProject("tool", "The Tool",
        [
            new StandupItem(new StandupHeading("PR 3", "The kanban", "https://github.com/owner/repo/pull/3", "s"), null, [],
                [new StandupPart("t1", null, [new StandupLine("Spec accepted at 21:52.", "s")])], Now),
        ], [], [new StandupLine("The Tool: 4 of 27 objectives met.", "s")]),
    ],
    [new StandupLine("Ticks, decisions and stages are recorded from Thursday 26 November at 20:00; earlier ones are not shown.", "s")]);

    [Test]
    public void TheText_IsTheWholeReport_ReadyToReadAloud()
    {
        Assert.That(StandupText.Of(Report), Is.EqualTo(string.Join(Environment.NewLine,
            "Morning standup, Friday 27 November 2026",
            "Since Thursday 26 November 00:00, up to 09:00 today.",
            "Ticks, decisions and stages are recorded from Thursday 26 November at 20:00; earlier ones are not shown.",
            "",
            "FIXING BUGS",
            "",
            "ABC-1: [Support] The list leaks",
            "https://example.atlassian.net/browse/ABC-1",
            "Now: at Fix, stopped.",
            "Objective 0.3, Fix ABC-1: met, 3 of 3 criteria.",
            "- Fix (Web): Worked on from 14:16 to 15:47.",
            "- Verify (Api): Reported go to Bugs lead at 09:06.",
            "",
            "Not on a work item",
            "",
            "Bug triage",
            "- Duties ran 57 times.",
            "",
            "THE TOOL",
            "",
            "PR 3: The kanban",
            "https://github.com/owner/repo/pull/3",
            "- Spec accepted at 21:52.",
            "",
            "SUMMARY",
            "Fixing Bugs: 1 of 2 objectives met. 3 of 6 criteria ticked.",
            "The Tool: 4 of 27 objectives met.",
            "")));
    }

    [Test]
    public void TheText_HasNoMarkdownMarkers() =>
        Assert.That(StandupText.Of(Report), Does.Not.Contain("#").And.Not.Contain("**").And.Not.Contain("](").And.Not.Contain("> "));

    [Test]
    public void OneProjectsText_IsTheHeaderAndThatProjectOnly()
    {
        string text = StandupText.OfProject(Report, "tool");

        Assert.Multiple(() =>
        {
            Assert.That(text, Does.StartWith("Morning standup, Friday 27 November 2026"));
            Assert.That(text, Does.Contain("THE TOOL").And.Contain("The Tool: 4 of 27 objectives met."));
            Assert.That(text, Does.Not.Contain("FIXING BUGS").And.Not.Contain("Fixing Bugs: 1 of 2"));
        });
    }

    [Test]
    public void TheSummarysText_IsTheHeaderAndTheSummary()
    {
        string text = StandupText.OfSummary(Report);

        Assert.That(text, Does.Contain("SUMMARY").And.Not.Contain("ABC-1"));
    }

    [Test]
    public void APastDay_SaysWhereItsSpanEnds()
    {
        StandupReport past = Report with { Span = StandupDay.For(new DateOnly(2026, 11, 26), Now, TimeZoneInfo.Utc) };

        Assert.That(StandupText.Of(past), Does.Contain("Since Wednesday 25 November 00:00, up to Friday 27 November 00:00."));
    }

    [Test]
    public void TheMarkdown_LinksTheHeadings_EscapesTheirText_AndListsTheLines()
    {
        string markdown = StandupMarkdown.Of(Report);

        Assert.Multiple(() =>
        {
            Assert.That(markdown, Does.StartWith("# Morning standup, Friday 27 November 2026"));
            Assert.That(markdown, Does.Contain("## Fixing Bugs"));
            Assert.That(markdown, Does.Contain(@"### [ABC-1](https://example.atlassian.net/browse/ABC-1): \[Support\] The list leaks"));
            Assert.That(markdown, Does.Contain("- **Fix (Web):** Worked on from 14:16 to 15:47."));
            Assert.That(markdown, Does.Contain("### Not on a work item"));
            Assert.That(markdown, Does.Contain("#### Bug triage"));
            Assert.That(markdown, Does.Contain("## Summary"));
            Assert.That(markdown, Does.Contain("> Ticks, decisions and stages are recorded from"));
        });
    }

    [Test]
    public void TheFileName_IsStandupAndTheDay() =>
        Assert.That(StandupMarkdown.FileName(new DateOnly(2026, 11, 27)), Is.EqualTo("standup-2026-11-27.md"));
}
