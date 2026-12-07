using Theseus.Tests.Architecture;

namespace Theseus.Tests.Repository;

/// <summary>
/// The help covers PR 4 (1.1d AC 45 to 54): Group by and what the view grouped by objectives shows, and Properties in a
/// narrow window, with Esc closing it first among the shortcuts.
/// </summary>
[TestFixture]
public class ProjectViewGroupingDocsTests
{
    private static string Doc(string name) => File.ReadAllText(Path.Combine(new SourceTree().Root, "docs", name));

    [TestCase("## Rounds and work, or Objectives only")]
    [TestCase("**Rounds and work | Objectives only**")]
    [TestCase("**View > Group by > Project by rounds and work**")]
    [TestCase("**No work started yet**")]
    [TestCase("**Not in project.md**")]
    [TestCase("**← handed on from …**")]
    [TestCase("**Add objective…**")]
    [TestCase("**Rename objective…**")]
    [TestCase("**Properties\nhidden: the window is too narrow**")]
    [TestCase("close it with **×** or **Esc**")]
    public void TheProjectViewPage_Covers(string part)
    {
        Assert.That(Doc("project-view.md").Replace("\r\n", "\n", StringComparison.Ordinal), Does.Contain(part));
    }

    [Test]
    public void TheShortcuts_SayEscClosesPropertiesFirst_InAProjectsView()
    {
        Assert.That(Doc("shortcuts.md"), Does.Contain("| Esc | Clear selected text; otherwise close Properties when it is open over the view;"));
    }
}
