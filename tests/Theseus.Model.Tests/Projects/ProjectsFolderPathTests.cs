using Theseus.Model.Projects;
using Theseus.Infrastructure.Persistence.Projects;

namespace Theseus.Tests.Projects;

/// <summary>
/// A projects folder pasted with the full stop of the sentence it came from
/// is the folder Windows means, so the watcher, which fails on the typed form, watches it.
/// </summary>
[TestFixture]
public class ProjectsFolderPathTests
{
    [TestCase(@"C:\projects", @"C:\projects")]
    [TestCase(@"C:\projects.", @"C:\projects")]
    [TestCase(@"  C:\projects .  ", @"C:\projects")]
    [TestCase("", "")]
    [TestCase("   ", "")]
    [TestCase(null, "")]
    public void ATypedFolder_IsTheFolderWindowsMeans(string? typed, string meant) =>
        Assert.That(ProjectsFolderPath.Normalize(typed), Is.EqualTo(meant));

    [Test]
    public void AFolderTypedWithAFullStop_IsWatched_AndReadAsTheFolder()
    {
        using TestProjectsFolder projects = TestProjectsFolder.Create();
        projects.Write("a-project/project.md", TestProjectsFolder.ProjectText("A project"));
        using ProjectFolderWatcher watcher = new ProjectFolderWatcher(TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(1));

        Assert.That(watcher.Watch(projects.Folder + "."), Is.EqualTo(ProjectFolderWatch.Started));
        Assert.That(new ProjectFileRepository().ReadAll(projects.Folder + ".").Single().Folder, Is.EqualTo(projects.Home("a-project")));
    }
}
