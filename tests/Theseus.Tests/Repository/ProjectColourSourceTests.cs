using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Theseus.Tests.Repository;

/// <summary>
/// One colour per project in every part of Theseus (Nigel, 2026-11-28: "colours form a key distinguisher between tabs in
/// all parts of the user experience"). The board's project card, the project's tab and its kanban row each take their
/// colour from ProjectColours.Of over the colours ProjectColoursFor saved, and nothing else in the app gives a project
/// a colour, so the three cannot drift. A new place that colours a project must be added here, from the same source.
/// </summary>
[TestFixture]
public partial class ProjectColourSourceTests
{
    [Test]
    public void TheBoardCard_TheTab_AndTheKanbanRow_TakeTheirColourFromProjectColoursOf()
    {
        var shell = Source("ViewModels", "ShellViewModel.cs");
        var kanban = Source("ViewModels", "ShellViewModel.Kanban.cs");

        Assert.Multiple(() =>
        {
            Assert.That(shell, Does.Contain("card.ColourHex = ProjectColours.Of(colours, reading.Name)"), "the board's project card");
            Assert.That(Regex.IsMatch(shell, @"ProjectTabViewModel\.For\([^;]*name => ProjectColours\.Of\(colours, name\)"), Is.True, "the tabs");
            Assert.That(kanban, Does.Contain("var colours = ProjectColoursFor("), "the kanban reads the saved colours");
            Assert.That(kanban, Does.Contain("var colour = ProjectColours.Of(colours, name);"), "the kanban's rows");
            Assert.That(ColourAssignments(kanban), Is.All.EqualTo("ColourHex = colour"), "every kanban row takes that colour");
        });
    }

    [Test]
    public void EveryColoursDictionary_ThoseThreeRead_ComesFromProjectColoursFor()
    {
        var shell = Source("ViewModels", "ShellViewModel.cs") + Source("ViewModels", "ShellViewModel.Kanban.cs");
        var colourDictionaries = Regex.Matches(shell, @"var colours = (?<from>[^;]+);").Select(match => match.Groups["from"].Value);

        // Project properties writes a newly chosen colour into the saved colours, which is the source itself.
        Assert.That(colourDictionaries.Where(from => !from.StartsWith("new Dictionary<string, string>(settings.ProjectColours", StringComparison.Ordinal)),
            Is.Not.Empty.And.All.StartsWith("ProjectColoursFor("));
    }

    [Test]
    public void NothingElseInTheApp_GivesAProjectAColour()
    {
        var assignments = Directory.EnumerateFiles(Path.Combine(AppRoot(), "ViewModels"), "*.cs")
            .SelectMany(file => ColourAssignments(File.ReadAllText(file)).Select(line => $"{Path.GetFileName(file)}: {line}"));

        // Workstream colours (the terminal tab palette) and tag colours are their own kinds of colour, not a project's.
        Assert.That(assignments, Is.EquivalentTo(new[]
        {
            "NewWorkstreamViewModel.cs: ColourHex = _colours.Allocate(new ColourAllocationState(ColoursInUse(), []))",
            "ProjectTabViewModel.cs: ColourHex = colourOf?.Invoke(reading.Name)",
            "ShellViewModel.cs: card.ColourHex = ProjectColours.Of(colours, reading.Name) ?? ProjectCardViewModel.NoColour",
            "ShellViewModel.Kanban.cs: ColourHex = colour",
            "ShellViewModel.Kanban.cs: ColourHex = colour",
            "TagFilterRowViewModel.cs: ColourHex = colourHex",
        }));
    }

    // Each "ColourHex = ..." up to the comma, semicolon or brace that ends it outside any brackets.
    private static IEnumerable<string> ColourAssignments(string source)
    {
        foreach (Match match in ColourAssignment().Matches(source))
        {
            var depth = 0;
            var end = match.Index + match.Length;

            while (end < source.Length && (depth > 0 || source[end] is not (',' or ';' or '}' or '\r' or '\n')))
            {
                depth += source[end] switch { '(' or '[' => 1, ')' or ']' => -1, _ => 0 };
                end++;
            }

            yield return source[match.Index..end].Trim();
        }
    }

    [GeneratedRegex(@"[\w.]*ColourHex = ")]
    private static partial Regex ColourAssignment();

    private static string Source(params string[] path) => File.ReadAllText(Path.Combine([AppRoot(), .. path]));

    private static string AppRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "..", "src", "Theseus.App"));
}
