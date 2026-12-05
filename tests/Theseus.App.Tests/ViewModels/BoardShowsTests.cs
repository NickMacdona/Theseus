using Theseus.App.ViewModels;
using Theseus.Model.Settings;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// The board shows all cards, only the project cards, or only the workstreams (Nigel, 2026-11-23: "a button to show only
/// projects, or show only workstreams or show all"), and remembers which.
/// </summary>
[TestFixture]
public class BoardShowsTests
{
    private static (BoardFixture Fixture, ProjectCardViewModel Project) Board()
    {
        BoardFixture fixture = new BoardFixture().With("ad-hoc").With("other");
        fixture.Board.Refresh();
        ProjectCardViewModel project = new ProjectCardViewModel("bym-mcp", "BuildYourMarket MCP");
        fixture.Board.ShowProjects([project]);

        return (fixture, project);
    }

    private static bool OnBoard(BoardFixture fixture, ProjectCardViewModel project) =>
        fixture.Board.Cells.Any(cell => cell.Projects.Contains(project));

    [Test]
    public void ByDefault_TheBoardShowsProjectsAndWorkstreams()
    {
        (BoardFixture? fixture, ProjectCardViewModel? project) = Board();

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Board.ShowsAll, Is.True);
            Assert.That(fixture.Board.GridCards, Has.Count.EqualTo(2));
            Assert.That(OnBoard(fixture, project), Is.True);
        });
    }

    [Test]
    public void ShowingProjects_LeavesOnlyTheProjectCards()
    {
        (BoardFixture? fixture, ProjectCardViewModel? project) = Board();

        fixture.Board.ShowsProjects = true;

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Board.GridCards, Is.Empty);
            Assert.That(OnBoard(fixture, project), Is.True);
        });
    }

    [Test]
    public void ShowingWorkstreams_LeavesOnlyTheWorkstreams()
    {
        (BoardFixture? fixture, ProjectCardViewModel? project) = Board();

        fixture.Board.ShowsWorkstreams = true;

        Assert.Multiple(() =>
        {
            Assert.That(fixture.Board.GridCards, Has.Count.EqualTo(2));
            Assert.That(OnBoard(fixture, project), Is.False);
        });
    }

    [Test]
    public void TheChoice_IsRemembered()
    {
        (BoardFixture? fixture, ProjectCardViewModel _) = Board();

        fixture.Board.ShowsProjects = true;

        Assert.That(fixture.Settings.BoardShows, Is.EqualTo(BoardShows.Projects));
    }

    [Test]
    public void ASearch_CountsOnlyWhatTheChoiceShows_AndSaysHowManyItHides()
    {
        // Review: with Projects chosen, "3 of 40 cards match" counted cards the board was not showing.
        (BoardFixture? fixture, ProjectCardViewModel _) = Board();
        fixture.Board.ShowsProjects = true;

        fixture.Board.Search.Text = "ad-hoc";

        Assert.That(fixture.Board.Search.StatusText, Does.StartWith("No card matches").And.Contain("1 more hidden by Show"));
    }

    [Test]
    public void AHiddenKind_IsSaidInTheStatusBar()
    {
        (BoardFixture? fixture, ProjectCardViewModel _) = Board();

        fixture.Board.ShowsWorkstreams = true;

        Assert.That(fixture.Board.ShowsNote, Is.EqualTo("showing workstreams only"));
    }

    [Test]
    public void WhileTheArchiveShows_TheChoiceHidesNothing()
    {
        (BoardFixture? fixture, ProjectCardViewModel _) = Board();
        fixture.Board.ShowsProjects = true;

        fixture.Board.ShowArchived = true;

        Assert.That(fixture.Board.ShowsNote, Is.Empty, "the archive holds workstreams only, so Projects would show nothing at all");
    }

    [Test]
    public void TheStatusBar_AddsNoSeparator_WhileAllShow()
    {
        // Walkthrough row 0: "93 workstreams · · none selected".
        (BoardFixture? fixture, ProjectCardViewModel _) = Board();

        Assert.That(fixture.Board.ShowsNoteInStatus, Is.Empty);

        fixture.Board.ShowsProjects = true;

        Assert.That(fixture.Board.ShowsNoteInStatus, Is.EqualTo("  ·  showing projects only"));
    }
}
