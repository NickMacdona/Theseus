using Theseus.Model.Board;
using Theseus.Model.Primitives;

namespace Theseus.Tests.Board;

/// <summary>
/// Each project's own colour: from a project palette none of whose colours is a
/// workstream colour, so however many workstreams there are a project never shares a card's colour; two projects avoid
/// each other's while the palette has room; a saved project colour is kept, and one from outside the palette given again.
/// </summary>
[TestFixture]
public class ProjectColoursTests
{
    [Test]
    public void TheProjectPalette_SharesNoColourWithTheWorkstreamPalette()
    {
        Assert.That(ProjectColourPalette.All, Has.Count.EqualTo(16));
        Assert.That(ProjectColourPalette.All.Where(TabColourPalette.Contains), Is.Empty);
    }

    [Test]
    public void ABoardWhoseWorkstreamsHoldEveryWorkstreamColour_StillGivesAProjectAColourNoWorkstreamHas()
    {
        // About a hundred workstreams: every one of the sixteen workstream colours held six times over.
        List<string> workstreams = Enumerable.Range(0, 100).Select(index => TabColourPalette.All[index % TabColourPalette.All.Count]).ToList();

        IReadOnlyDictionary<string, string> colours = ProjectColours.Assign(new Dictionary<string, string>(), ["theseus", "bym"]);

        Assert.That(colours.Values, Has.None.AnyOf(workstreams.Distinct().ToArray()));
        Assert.That(colours.Values, Is.All.Matches<string>(ProjectColourPalette.Contains));
    }

    [Test]
    public void TheSixteenColours_StandApart_FromEachOtherAndFromEveryWorkstreamColour()
    {
        IEnumerable<double> pairs = ProjectColourPalette.All.SelectMany((first, index) => ProjectColourPalette.All.Skip(index + 1)
            .Select(second => OkLabConverter.Distance(OkLabConverter.FromHex(first), OkLabConverter.FromHex(second))));
        IEnumerable<double> fromWorkstreams = ProjectColourPalette.All.SelectMany(project => TabColourPalette.All
            .Select(workstream => OkLabConverter.Distance(OkLabConverter.FromHex(project), OkLabConverter.FromHex(workstream))));

        Assert.That(pairs.Min(), Is.GreaterThanOrEqualTo(0.065), "no two project colours are near twins");
        Assert.That(fromWorkstreams.Min(), Is.GreaterThanOrEqualTo(0.08), "a project never looks like a workstream");
    }

    [Test]
    public void ProjectsSharingAColour_AreSpreadOut_TheLaterNameTakingAnUnusedOne()
    {
        string red = ProjectColourPalette.All[0];
        IReadOnlyDictionary<string, string> saved = new Dictionary<string, string> { ["bug-fixing"] = red, ["buildyourmarket"] = red };

        IReadOnlyDictionary<string, string> colours = ProjectColours.Assign(saved, ["bug-fixing", "buildyourmarket"]);

        Assert.That(colours["bug-fixing"], Is.EqualTo(red), "the first in name order keeps it");
        Assert.That(colours["buildyourmarket"], Is.Not.EqualTo(red).And.Matches<string>(ProjectColourPalette.Contains));
        Assert.That(ProjectColours.Assign(colours, ["bug-fixing", "buildyourmarket"]), Is.SameAs(colours), "spread once, then kept");
    }

    [Test]
    public void WithMoreProjectsThanColours_EveryColourIsUsed_AndNothingMovesAgain()
    {
        List<string> names = Enumerable.Range(1, 20).Select(index => $"p{index:00}").ToList();

        IReadOnlyDictionary<string, string> colours = ProjectColours.Assign(new Dictionary<string, string>(), names);

        Assert.That(colours.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count(), Is.EqualTo(16));
        Assert.That(ProjectColours.Assign(colours, names), Is.SameAs(colours));
    }

    [Test]
    public void TwoProjects_AvoidEachOthersColour_WhileThePaletteHasRoom()
    {
        List<string> names = Enumerable.Range(1, 8).Select(index => $"p{index}").ToList();

        IReadOnlyDictionary<string, string> colours = ProjectColours.Assign(new Dictionary<string, string> { ["p3"] = ProjectColourPalette.All[0] }, names);

        Assert.That(colours.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count(), Is.EqualTo(8));
        Assert.That(colours["p3"], Is.EqualTo(ProjectColourPalette.All[0]), "a colour once given is kept");
    }

    [Test]
    public void ASavedColourFromOutsideTheProjectPalette_IsGivenAgain_AndOneInsideItIsKept()
    {
        IReadOnlyDictionary<string, string> saved = new Dictionary<string, string> { ["old"] = "#208DD7", ["Theseus"] = "#5E4BB0" };

        IReadOnlyDictionary<string, string> colours = ProjectColours.Assign(saved, ["old", "theseus"]);

        Assert.That(ProjectColours.Of(saved, "old"), Is.Null, "a workstream colour is not a project's");
        Assert.That(colours["old"], Is.Not.EqualTo("#208DD7").And.Matches<string>(ProjectColourPalette.Contains));
        Assert.That(colours["old"], Is.Not.EqualTo("#5E4BB0"));
        Assert.That(ProjectColours.Of(colours, "THESEUS"), Is.EqualTo("#5E4BB0"));
    }

    [Test]
    public void WithEveryProjectColoured_NothingChanges_AndTheSameColoursComeBack()
    {
        IReadOnlyDictionary<string, string> saved = new Dictionary<string, string> { ["Theseus"] = "#5E4BB0" };

        Assert.That(ProjectColours.Assign(saved, ["theseus"]), Is.SameAs(saved));
    }

    [Test]
    public void ColoursAreGivenInNameOrder_WhateverOrderTheProjectsAreRead()
    {
        IReadOnlyDictionary<string, string> one = ProjectColours.Assign(new Dictionary<string, string>(), ["b", "a", "c"]);
        IReadOnlyDictionary<string, string> other = ProjectColours.Assign(new Dictionary<string, string>(), ["c", "a", "b"]);

        Assert.That(one.OrderBy(entry => entry.Key), Is.EqualTo(other.OrderBy(entry => entry.Key)));
    }
}
