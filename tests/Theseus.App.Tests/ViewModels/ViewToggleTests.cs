using Theseus.App.ViewModels;

namespace Theseus.Tests.ViewModels;

/// <summary>Why a project command cannot act: on the board, or on All projects with no project's view open.</summary>
[TestFixture]
public class ViewToggleTests
{
    [Test]
    public void ProjectCommandsSayWhyTheyAreOff_OnTheBoardAndOnAllProjects()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ViewToggle.WhyNoProject(inView: false, allProjects: false), Is.EqualTo("Open a project to act on it"));
            Assert.That(ViewToggle.WhyNoProject(inView: true, allProjects: true), Is.EqualTo("Open a project's tab to act on it"));
            Assert.That(ViewToggle.WhyNoProject(inView: true, allProjects: false), Is.Null);
        });
    }
}
